---
title: "auto-update: design"
status: planned
updated: 2026-12-12
summary: "Install kind marker, signed SHA256SUMS, asset selection from the GitHub feed, a staging folder, and replacement by the new version itself (--finish-update) or by the Inno installer, with --self-check before the old copy is removed."
---
# Design: auto-update

Requirements: [requirements.md](requirements.md). Work order: [tasks.md](tasks.md).

## Overview

```mermaid
flowchart LR
  A[Update check<br/>ReleaseFeed] --> B{Package for<br/>this install?}
  B -- no --> N[Notify only<br/>release page / package command]
  B -- yes --> C[Download to<br/>updates/&lt;version&gt;/]
  C --> D[Verify signature<br/>and SHA-256]
  D -- fails --> X[Delete, log, say why]
  D -- ok --> E[Stage: unpack / mount]
  E --> F[User: Install and restart]
  F --> G[Toucan closes normally]
  G --> H{Kind}
  H -- installer --> I[Waiter runs ToucanSetup<br/>silently into the same folder]
  H -- portable / tarball / macOS --> J[Staged Toucan<br/>--finish-update]
  I --> K[Self-check, start new version]
  J --> K
  K -- self-check fails --> R[Put old copy back,<br/>start it, say why]
```

Everything up to *Stage* runs while Toucan is open and can be cancelled. Nothing in the install folder changes until Toucan has closed.

## Where the code goes

| Piece | Project | Notes |
|---|---|---|
| `InstallKind`, `InstallInfo` (reads `install-kind`, install folder, writability) | `Toucan.Core/Updates/` | Pure, tested with temp folders. |
| `UpdatePackage` (asset choice by kind, OS, architecture and version) | `Toucan.Core/Updates/` | Asset names follow `tools/release_assets.py`'s `expected()`. One table, tested against it. |
| `SignedChecksums` (parse `SHA256SUMS.txt`, verify `.sig` against built-in keys) | `Toucan.Core/Updates/` | `ECDsa.VerifyData(..., HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)`. |
| `UpdateDownloader` (HTTP, resume, size cap, host allow-list, progress) | `Toucan.Core/Updates/` | Takes an `HttpClient` so tests use a fake handler. |
| `UpdateJournal` (`updates/journal.json`: version, kind, paths, step) | `Toucan.Core/Updates/` | Written atomically (`AtomicFile`), read on every start. |
| `UpdateApplier` per kind (`InstallerApplier`, `FolderApplier`, `MacAppApplier`) | `Toucan.Avalonia/Services/Updates/` | Process start and OS tools live here. |
| `--finish-update <journal>` | `Toucan.Avalonia/Program.cs` | Next to `--self-check`, before Avalonia starts. |
| Settings → About, notice actions, progress | `OptionsViewModel.Appearance.cs`, `MainWindowViewModel.Updates.cs` | Uses the existing notification and dialog managers. |

`ReleaseFeed`/`ParseReleases` already read the GitHub releases list. They also keep each release's `assets` (`name`, `size`, `browser_download_url`), so no second request is needed to find the package.

## Install kind

Each packaging script writes a one-line `install-kind` file into the app folder:

| Script | File location | Value |
|---|---|---|
| `publish.ps1 installer` (Inno) | `{app}\install-kind` | `windows-installer` |
| `publish.ps1 portable` | next to `Toucan.exe` in the ZIP | `windows-portable` |
| `build-macos-app.sh` | `Toucan.app/Contents/Resources/install-kind` | `macos-app` |
| `build-linux-packages.sh` tarball | next to `Toucan` | `linux-tarball` |
| `build-linux-packages.sh` `.deb` / `.rpm` | `/opt/toucan/install-kind` | `linux-deb` / `linux-rpm` |
| `Build-Msix.ps1` | package root | `msix` |

No file means a development build. A file Toucan cannot write next to, such as an all-users install under `Program Files` or a macOS app in a folder the user cannot write, turns any kind into notify only, with a sentence saying why.

## Release side

- `release.yml`'s draft job signs the checksum list after `release_assets.py` writes it:
  `openssl dgst -sha256 -sign "$KEY" -out dist/SHA256SUMS.txt.sig dist/SHA256SUMS.txt`, with the PEM key from the `UPDATE_SIGNING_KEY` secret.
- `release_assets.py` requires `SHA256SUMS.txt.sig` next to `SHA256SUMS.txt` once `--require-signature` is passed. The workflow passes it from rc.2 on.
- The app carries a list of accepted public keys (`UpdateKeys.cs`, PEM). Rotation: add the new key in one release, sign with it from the next one, and drop the old key one release later.
- Losing the key means a release signed with a new key that older versions do not accept. Those users update by hand once. [release-signing.md](../../release-signing.md) records where the key lives and who holds it.

## Choosing the package

`UpdatePackage.For(release, install)` returns the asset or null:

| Kind | Asset |
|---|---|
| `windows-installer` | `ToucanSetup-<v>.exe` |
| `windows-portable` | `Toucan-<v>-portable-x64.zip` |
| `macos-app` | `Toucan-<v>-osx-arm64.dmg` or `-osx-x64.dmg`, by `RuntimeInformation.ProcessArchitecture` (not the OS architecture, so an x64 build under Rosetta stays x64 unless the user switches) |
| `linux-tarball` | `Toucan-<v>-linux-x64.tar.gz` or `-linux-arm64.tar.gz` |
| others | null (notify only) |

The release must be newer than the running version (`ReleaseVersion`), and the asset name must appear in the signed checksum list. The version is part of every file name, so the signature also binds the version. That stops an older signed release from being offered as an update.

## Download and verify

- **Location:** `<user data>/Toucan/updates/<version>/`, created with user-only permissions. Older version folders are removed once an update to a newer one has finished.
- **Hosts:** HTTPS only. Requests, including redirects, are limited to `api.github.com`, `github.com`, `objects.githubusercontent.com` and `release-assets.githubusercontent.com`. Any other host fails the download.
- **Size:** refused when it exceeds the asset's listed `size`, or 500 MB.
- **Resume:** the partial file is `<name>.part`, resumed with a `Range` request.
- **Verify order:** download `SHA256SUMS.txt` and `.sig`, verify the signature, find the package line, download the package, compare SHA-256, then rename `.part` to its final name. Any failure deletes the package and logs `Toucan.Update` with the step and reason.
- **macOS staging:** `hdiutil attach -nobrowse -readonly -mountpoint <tmp>`, copy `Toucan.app` to `<target folder>/.Toucan-<version>.app` with `ditto`, detach, then `codesign --verify --deep --strict`. Once builds are Developer ID signed (REL-02), `codesign -dv` must also show Toucan's team ID; until then the builds are ad-hoc signed and the signed checksum list is what proves the package is ours. A file Toucan downloads itself gets no quarantine attribute, so Gatekeeper does not prompt for the staged copy.
- **Portable and tarball staging:** unpack to `<install folder>.update-<version>` next to the install folder, on the same volume, so the swap is a rename.

## Applying

### Closing first

*Install and restart* goes through the normal quit path (`MainWindowViewModel.RequestCloseAsync`). Unsaved edits get the usual prompt, and *Quit now* keeps a recovery draft. If close is cancelled, nothing happens. Before closing, Toucan looks for other processes started from the same install folder. If there are any, it asks the user to close them and offers *Try again*. The journal is written with step `ready` and the open project's path.

### Portable, tarball and macOS: the new version applies itself

The old Toucan starts the **staged** executable with `--finish-update <journal>` and exits. The staged copy then works through these steps:

1. Waits for the old process ID to exit, up to 60 s. On timeout it leaves everything as it was and starts the old copy with a message.
2. Renames the install folder (or `Toucan.app`) to `<name>.previous-<old version>`, then renames the staged copy into place. Journal step: `swapped`.
3. Runs `<target> --self-check`. If that fails, it renames both back (step `rolled-back`), starts the old copy, and the old copy shows why.
4. Starts `<target>` with the project path and exits. The new version records `updater` in the version history, shows *Updated to Toucan x*, and deletes `.previous-*` once its window has opened (step `done`).

Both renames are within one folder, so a crash between them leaves either the old name or the `.previous` name. On every start, the journal decides whether to finish or undo.

### Windows installer

The staged item is `ToucanSetup-<v>.exe`, which is not Toucan, so a short waiter runs it:

```
powershell -NoProfile -NonInteractive -WindowStyle Hidden -Command
  Wait-Process -Id <pid> -Timeout 60;
  $p = Start-Process '<setup>' -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/CURRENTUSER','/NORESTART','/DIR="<install folder>"' -Wait -PassThru;
  & '<install folder>\Toucan.exe' --self-check; Start-Process '<install folder>\Toucan.exe' -ArgumentList '<project>'
```

The real command is built with proper quoting in `InstallerApplier` and logged. The installer replaces files in place, the same as running it by hand. If it fails, the old files stay, because Inno writes to the same folder and rolls back on error. The new Toucan reads the setup exit code from the journal and shows it. `installer.iss` gets `AppMutex=ToucanAppMutex`, and Toucan creates that mutex, so a silent setup never overwrites a running copy.

### Package-managed and read-only installs

`.deb`/`.rpm`: the notice says *Toucan x is available* with the command (`sudo apt install ./toucan_<v>_<arch>.deb`, or the `dnf` equivalent) and the download page. Read-only folders: the notice says the folder cannot be written and offers the release page.

## Settings and notices

- `AppOptions.UpdateMode`: `Off` / `Notify` / `Install`. It replaces `CheckForUpdatesOnStartup`: `false` reads as `Off`, `true` as `Notify`, and unknown settings are kept as before.
- **Settings → About:** the mode, the channel, *Check now*, the last check (the existing `UpdateCheckRecord` line), and, when a package is staged, *Install <version> and restart*.
- **Update notice actions:** *Download and install* (when this install can), *What's new*, *Later*. While downloading, the notification shows progress and *Cancel*. When the package is ready: *Install and restart* or *Next time*. *Next time* installs when Toucan is closed from then on, still without a prompt mid-session.
- **Channel:** when the running version has a pre-release label and the user never chose a channel, the check uses Preview (fixes APP-07).

## Logging and diagnostics

Every step logs one `Toucan.Update` line: `check`, `download start/finish`, `verify ok/failed (<step>)`, `apply <kind>`, `swap`, `self-check ok/failed`, `rolled back`, `done`. `version-history.json` entries gain `how: manual|updater`. The Send Feedback diagnostics add the journal's last step and error.

## Testing

- **Unit (Core):** install-kind detection; package choice for each kind and architecture; checksum parsing; signature valid, wrong key, truncated, list without the file; downgrade refused; host allow-list and redirects; size cap; resume.
- **Applier (temp folders):** the folder swap and rollback, with a fake `--self-check` that fails, and a crash at each journal step followed by a restart that finishes or undoes.
- **Headless UI:** settings migration from `CheckForUpdatesOnStartup`; notice actions per kind; *Next time*.
- **Release:** `release_assets.py --require-signature` refuses a set without `.sig`; the workflow verifies the signature with the public key it ships.
- **End to end:** see [tasks](tasks.md#phase-5-rehearse-before-tagging-rc2). A test feed (`TOUCAN_UPDATE_FEED`, honoured only by builds with `TOUCAN_UPDATE_FEED_ALLOWED` defined, never by release builds) points at a fork's releases, signed with a test key that only those builds accept.

## Alternatives considered

| Option | Why not for 1.0 |
|---|---|
| **Velopack** | Installs to its own layout, replaces Inno Setup on Windows and the DMG on macOS, and supports only AppImage on Linux. V1-40 to V1-45 test the current packages, and switching would restart that work in the middle of the RC cycle. Worth another look for 1.x, together with delta updates and AppImage. |
| **NetSparkleUpdater** | Signed appcasts and an Avalonia UI. It still needs a per-OS install step for DMG, portable and tarball, plus an appcast feed next to GitHub Releases. Most of the work stays, and a second feed is added. |
| **Open the release page only (today)** | Testers stay on old RCs, and every upgrade check is manual. |
| **Ask the OS store or package manager** | Toucan is not in a store. APT/DNF repositories are 1.x. |
