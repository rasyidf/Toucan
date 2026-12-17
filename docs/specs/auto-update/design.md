---
title: "auto-update: design"
status: in-progress
updated: 2026-12-14
summary: "Install kind marker, signed SHA256SUMS, download with progress and a host list, and a script that replaces Toucan after it quits, puts the old copy back on failure and leaves a result for the next start."
---
# Design: auto-update

Requirements: [requirements.md](requirements.md). Work order: [tasks.md](tasks.md).

## Overview

```mermaid
flowchart LR
  A[Update check<br/>ReleaseFeed] --> B{Can this install<br/>update itself?}
  B -- no --> N[Notify only<br/>View release]
  B -- yes --> C[Download with<br/>progress and cancel]
  C --> D[Verify signature<br/>and SHA-256]
  D -- fails --> X[Delete, log, say why]
  D -- ok --> F{How Toucan closes}
  F -- Restart and install --> G[Script waits<br/>for Toucan to exit]
  F -- normal quit --> G
  G --> H[Replace, self-check]
  H -- ok --> K[Result: done]
  H -- fails --> R[Old copy back<br/>Result: step and reason]
  K --> S[Next start reads the result]
  R --> S
```

Download and verification run while Toucan is open and can be cancelled. Nothing in the install folder changes until Toucan has closed. After *Restart and install*, the script starts Toucan again. After a normal quit, it does not.

## First version

The first version is in the code (`UpdateDownload`, `UpdateKeys`, `UpdateInstaller`). On 2026-12-14 each difference from the original design was decided. This page describes the result. Implementation status is separate from the remaining package checks and test-feed rehearsal in [tasks](tasks.md).

| Topic | Decision | State |
|---|---|---|
| Replacing the app | Keep the script. The new version does not apply itself, and there is no journal | In the code |
| Settings | Keep the two switches. No single Off / Notify / Install choice | In the code |
| Keys | Keep one public key, with an offline copy of the private key | In the code |
| Folder safety | Replace a portable or tarball folder only when it holds nothing but Toucan | In the code |
| Release check | The signing step stops the release without a key and verifies with the shipped public key, so `release_assets.py` needs no check of its own | In the code |
| Restart | Start again only after *Restart and install* | Implemented |
| Failures | A result file, shown on the next start and used for version history and feedback | Implemented |
| Windows installer | A self-check after setup, with no way back | Implemented |
| Old copy | Removed once the new version's main window has opened | Implemented |
| A second Toucan | *Restart and install* asks to close it. A normal quit skips the install, and the next start says so | Implemented |
| Download | Progress and cancel in both places, and a limit on silence instead of 30 minutes in total. No resume | Implemented |
| Hosts | A fixed list, also for redirects | Implemented |
| Installs that cannot update | Keep *View release*, with one line that says this copy cannot update itself. No package commands and no extra markers | To build (the line) |

## Where the code goes

| Piece | Where | Notes |
|---|---|---|
| Download, signature and checksum | `Toucan.Core/Updates/UpdateDownload.cs`, `UpdateKeys.cs` | Takes an `HttpClient`. The key can be passed in, so tests can sign with their own |
| Result file | `Toucan.Core/Updates/UpdateResult.cs` (new) | Reads, checks and removes the file |
| Install kind, package choice, script | `Toucan.Avalonia/Services/UpdateInstaller.cs` | Starts processes and OS tools |
| Start of the script | `Toucan.Avalonia/Program.cs` | After the app has closed normally |
| Settings → About | `OptionsViewModel.Appearance.cs`, `OptionsDialog.axaml` | |
| Update notice | `MainWindowViewModel.EditorComfort.cs` | Uses the existing notifications |
| Report after an update | `MainWindowViewModel.Updates.cs` | Next to *Updated to Toucan x* |

## Install kind

| Package | Marker |
|---|---|
| Windows installer | `{app}\install-kind`: `windows-installer` |
| Windows portable ZIP | next to `Toucan.exe`: `windows-portable` |
| macOS app | `Toucan.app/Contents/Resources/install-kind`: `macos-app` |
| Linux tarball | next to `Toucan`: `linux-tarball` |
| `.deb`, `.rpm`, MSIX, development builds | none |

An install updates itself only when the marker matches the system, there is a package for its architecture, and Toucan can write where it must. Everything else is notify only: *View release*, with the line *This copy of Toucan cannot update itself. Get the new version from its release page.* The package commands stay in [install](../../install.md).

**Folder safety.** People unpack a ZIP or tarball into Downloads or next to a project. Those two packages also carry `install-files`, the list of their top-level entries. The folder is replaced only when it holds exactly those entries. The check runs again just before installing. Nothing is replaced through a symbolic link.

## Release side

- `release.yml`'s draft job runs `release_assets.py`, which writes `SHA256SUMS.txt`. `.github/scripts/sign-update-checksums.sh` then signs it into `SHA256SUMS.txt.sig` with the `UPDATE_SIGNING_KEY` secret and verifies the result with the public key that ships in the app. Without the secret, or with the wrong key, the job stops before a draft exists.
- The app carries one public key, `Toucan.Core/Updates/update-public.pem`.
- **Replacing the key:** one release is signed with the old key and carries the new public key. The next release is signed with the new key. Anyone who skips the release in between updates by hand once. A list of keys would have the same limit.
- **Losing the key:** the offline copy is used. If that is lost too, everyone updates by hand once. [Release signing](../../release-signing.md) records where the key is and who holds it.

## Choosing the package

| Kind | Asset |
|---|---|
| `windows-installer` | `ToucanSetup-<v>.exe` |
| `windows-portable` | `Toucan-<v>-portable-x64.zip` |
| `macos-app` | `Toucan-<v>-osx-arm64.dmg` or `-osx-x64.dmg`, by the process architecture, so an x64 build under Rosetta stays x64 |
| `linux-tarball` | `Toucan-<v>-linux-x64.tar.gz` or `-linux-arm64.tar.gz` |

The release must be newer than the running version, and the signed list must name the file exactly once. The version is part of every file name, so an older signed release cannot be offered as an update.

## Download and verify

- **Location:** a new temporary folder for each download. It is deleted when the download fails or is cancelled, and after the install.
- **Order:** `SHA256SUMS.txt` and `.sig`, the signature, the line for the package, the package, its SHA-256. The script checks the SHA-256 again before it uses the file.
- **Hosts:** HTTPS only. Downloads, including redirects, are limited to `github.com`, `objects.githubusercontent.com` and `release-assets.githubusercontent.com`. The updater follows redirects itself, at most five, and checks each one. If a host is refused, the message offers *View release*: GitHub may have moved its downloads, and then this version of Toucan can only be updated by hand.
- **Size:** at most 512 MiB.
- **Progress:** megabytes done and, when the server gives a length, the total. *Cancel* is there in Settings → About and on the update notice.
- **Time:** the download stops after 60 seconds without data. There is no limit on the whole download, so a slow connection can finish.
- **Interrupted:** *Retry* starts over.
- **Failure:** the message gives the reason: no connection, no data, a refused host, a wrong signature, a wrong checksum, or no space.

## Applying

### Closing

- **Restart and install** first looks for another Toucan from the same folder. If there is one, it asks the user to close it and offers *Try again*. Then Toucan closes the normal way, with the usual prompt for unsaved edits. If closing is cancelled, nothing is installed and the restart is forgotten. The update stays ready.
- **A normal quit** installs a ready update without asking. If another Toucan from the same folder is running, the install is skipped and the result says so.

Toucan writes the result file with the step `started`, starts the script and exits. Values reach the script as environment variables, never as part of its text.

### The script

`sh` on macOS and Linux, Windows PowerShell on Windows.

1. Wait for Toucan to exit.
2. Check the SHA-256 again.
3. Unpack into `<install folder>.update-<random>`, on the same volume, so the swap is a rename. On macOS, mount the DMG, copy the app with `ditto` and run `codesign --verify --deep --strict`. Once builds are Developer ID signed (REL-02), also check the team ID.
4. Run the new copy with `--self-check`.
5. Rename the old copy into the `.update-…` folder and the new one into its place.
6. Run `--self-check` again in the final place. If it fails, put the old copy back.
7. Write the result. After *Restart and install*, start Toucan with the project that was open. This also happens after a failure: then the old copy starts.

**Windows installer.** Steps 3 to 6 are one silent run of `ToucanSetup-<v>.exe` into the same folder, followed by `--self-check`. `AppMutex` keeps setup from replacing a running Toucan. There is no old copy to put back. If setup or the self-check fails, the result says so and points to the release page.

**What is not covered.** If the computer stops between the two renames in step 5, the app is missing from its place and the old copy is in the `.update-…` folder. Nothing can start to repair that, so [install](../../install.md) says how to move it back.

### The result file

`update-result` in Toucan's user data folder, next to `version-history.json`. It has one `name=value` per line, so both scripts can write it without a JSON library: `from`, `to`, `kind`, `step`, `code`, `stage` (the `.update-…` folder) and `pid` (the script).

| Last step | Next start |
|---|---|
| `done`, and this is the new version | The usual *Updated to Toucan x*. Version history records `updater`. The old copy is removed once the main window has opened |
| `skipped` | *Toucan x was not installed because another Toucan was running*, with *Download* |
| Any other, and the script has ended | *Toucan x was not installed*, the reason in plain words, *Retry* and *View release*. Leftovers are removed, but only when the running copy is in its usual place |
| Any other, and the script is still running | Nothing yet. The file stays |

Before Toucan deletes a `stage` folder, it checks that the path is next to its own install folder and has that folder's name followed by `.update-`. A changed result file cannot make it delete anything else. The file is removed once it has been reported. Its content stays in the log and in the feedback diagnostics.

## Settings and notices

- **Settings → About:** *Check when Toucan starts* (on) and *Automatically download and install updates* (off, and only for installs that can). Together they give off, notify and install. The second one is the user's consent to downloads without a click.
- **Also there:** the channel, *Check for updates*, *Download and install*, progress with *Cancel*, *View release*, and *Restart and install* when an update is ready.
- **Notice:** *Download*, then progress with *Cancel*, then *Restart and install*. Doing nothing installs at the next normal quit.
- **Channel:** a running pre-release follows Preview until the user chooses a channel (APP-07).

## Logging and diagnostics

`Toucan.Update` gets a line for the check, the start and end of the download, the verification, the start of the script and, on the next start, the result. New `version-history.json` entries get `how: manual|updater`; older entries have none. *Send Feedback* includes the last result.

## Testing

- **Core:** correct signature, wrong key, changed list, a list without the file or with it twice, wrong checksum, not newer, refused host, refused redirect, too large, silence, cancel. These use a fake HTTP handler and a test key.
- **Result file:** each row of the table above, a damaged file, and a `stage` path outside the install folder, which is never deleted.
- **Script, in temporary folders:** success, changed package, failing self-check before and after the swap (the tarball has these today), the result for each, and a restart only when asked. The same for the portable ZIP on Windows.
- **Headless UI:** what each kind of install offers, progress and cancel, *Restart and install* with a cancelled close, a second Toucan.
- **End to end:** see [tasks](tasks.md#phase-5-rehearse-before-tagging-rc2). A test feed (`TOUCAN_UPDATE_FEED`, only in builds with `TOUCAN_UPDATE_FEED_ALLOWED` defined, never in release builds) points at a fork's releases, signed with a test key that only those builds accept.

## Alternatives considered

| Option | Why not for 1.0 |
|---|---|
| **The new version applies itself** (`--finish-update` with a journal) | The original design. The script does the same job with a rollback and is already in the code. A journal would not help when the app is missing from its place |
| **Resume an interrupted download** | Partial files and more cases to test, for packages that are downloaded a few times a year |
| **Velopack** | Installs to its own layout, replaces Inno Setup on Windows and the DMG on macOS, and supports only AppImage on Linux. V1-40 to V1-45 test the current packages, and switching would restart that work in the middle of the RC cycle. Worth another look for 1.x, together with delta updates and AppImage. |
| **NetSparkleUpdater** | Signed appcasts and an Avalonia UI. It still needs a per-OS install step for DMG, portable and tarball, plus an appcast feed next to GitHub Releases. Most of the work stays, and a second feed is added. |
| **Open the release page only (rc.1)** | Testers stay on old RCs, and every upgrade check is manual. |
| **Ask the OS store or package manager** | Toucan is not in a store. APT/DNF repositories are 1.x. |
