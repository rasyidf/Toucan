---
title: "auto-update: requirements"
status: in-progress
progress: "rc.2 implementation in verification; signed test-feed rehearsal pending"
updated: 2026-12-14
summary: "Download, verify and install a newer Toucan from the app, for the Windows installer, portable ZIP, macOS app and Linux tarball, with a signed checksum list and a way back. Planned for 1.0.0-rc.2."
---
# Requirements: auto-update

> **Status, 2026-12-14.** A first version is in the code (RC2-21). Each difference from this spec was decided on 2026-12-14, and the requirements below include those decisions. The [design](design.md#first-version) lists what is built and what is still to build before rc.2. The context below describes rc.1.

## Context

Toucan 1.0.0-rc.1 checks for a newer release when it starts (at most once a day) and says so. It never downloads or installs anything. *Help → Download Update* opens the release page, and the user downloads, unpacks and replaces the app by hand:

- `UpdateService` and `ReleaseFeed` (`Toucan.Avalonia/Services/UpdateService.cs`) read the GitHub releases list, pick the newest one on the channel (`ReleaseVersion` orders pre-release labels), and find a release whose notes mention a crash.
- `AppOptions.CheckForUpdatesOnStartup` and `AppOptions.UpdateChannel` (`Stable` by default, or `Preview`) are the settings. `VersionHistory` records which versions ran, and the next start says which version you came from.
- Each release carries `SHA256SUMS.txt` and `build-provenance.json` (`tools/release_assets.py`). Windows and macOS builds are not code-signed for 1.0 (macOS builds are ad-hoc signed); code signing waits for funding ([REL-02](../../known-bugs.md#rel-02)). That makes the updater's own signature check the main protection.

Updating by hand is where release candidates lose testers. RC 1 testers on the default Stable channel are not even told about rc.2 (APP-07, fixed in rc.2 by RC2-13). Every RC from here needs the same upgrade checked (V1-45), so the updater pays off within the RC cycle.

**What rc.1 can and cannot test.** rc.1 has no download or install code, so **rc.1 cannot update itself to rc.2**. The rc.1 → rc.2 step is the baseline: discovery on the Preview channel, then a manual upgrade that keeps settings, accounts, saved secrets and projects (`install-upgrade` records). rc.2 is the first version that ships the updater. Its first real update is rc.2 → rc.3, and before rc.2 is tagged it is rehearsed against a test feed (see [tasks](tasks.md#phase-5-rehearse-before-tagging-rc2)).

## Goals

| | Goal |
| --- | --- |
| Specific | From *Settings → About* or the update notice, download the release package for this install, check it, and replace the running Toucan with it after it closes. Start the new version when the user chose *Restart and install*. |
| Measurable | rc.2 → rc.3 completes on Windows (installer and portable), macOS (Apple silicon and Intel) and the Linux x64 tarball with settings, accounts, secrets and recent projects kept, recorded as `auto-update@<OS>` evidence. A tampered package, a wrong checksum or a bad signature is refused in 100% of the tests for those cases. |
| Achievable | Uses the existing release feed, release assets and per-OS packages. No new installer technology, no delta updates, no background service. A short script replaces the app after it quits: there is no separate updater program to ship. |
| Relevant | Closes the testing gap for the rest of the RC cycle (V1-45), and moves "verified update download and installation" from the 1.x backlog into 1.0 (G6). |
| Time-bound | Lands in 1.0.0-rc.2, on the Preview channel and opt-in. Whether it is on by default in 1.0.0 is decided after rc.3 ([decisions](#decisions)). |

## Decisions

| Topic | Decision |
| --- | --- |
| Scope change | Automatic installation was planned for after 1.0. It moves into rc.2 because the RC cycle needs repeated upgrades (decided 2026-12-12). Feature freeze still holds for everything else. |
| Mechanism | Toucan's own updater on top of the existing GitHub feed and packages, rather than a framework such as Velopack or NetSparkle. Those would replace the Inno Setup installer, the DMG and the Linux packages, which are what V1-40 to V1-45 test. See [design](design.md#alternatives-considered). |
| Trust | `SHA256SUMS.txt` is signed in the release workflow with an ECDSA P-256 key held as a GitHub secret. Toucan carries the public key and refuses a package whose checksum list is unsigned, signed by another key, or does not list it. HTTPS alone is not enough, because Windows builds have no Authenticode signature. |
| Install kinds | **Updates itself:** Windows installer (per-user), Windows portable ZIP, macOS app, Linux tarball. **Notify only:** `.deb` and `.rpm` (the package manager owns `/opt/toucan`), MSIX, a folder Toucan cannot write to, and development builds. |
| Consent | Nothing is downloaded without a click, unless the user turns on *Automatically download and install updates*. Nothing is installed while Toucan runs. The two switches in Settings → About stay (decided 2026-12-14). Default stays *notify* for rc.2, with automatic installs opt-in (confirmed 2026-12-12). **(you)** Decide the 1.0.0 default after rc.3. |
| Replacing | A script replaces the app after it quits, with a self-check and the old copy put back on failure. It replaces the planned `--finish-update` (decided 2026-12-14). |
| Restart | Only after *Restart and install*. After a normal quit, the update is installed and Toucan stays closed (decided 2026-12-14). |
| Hosts and key | Downloads are limited to a fixed list of GitHub hosts. One public key, with an offline copy of the private key (decided 2026-12-14). |
| When | Everything in the design is built before rc.2 is tagged, so the rehearsal and rc.2 → rc.3 test the final behavior (decided 2026-12-14). |
| Channel for RCs | A running pre-release follows the Preview channel unless the user chose Stable after installing it. This also fixes APP-07 for rc.2 and later. |
| Way back | macOS, portable and tarball installs keep the previous copy until the new version's main window has opened. If it never opens, the previous copy is next to the app and can be moved back by hand. The Windows installer has no way back: the earlier installer is on its release page. |

## Requirements

1. The update check finds, for the newest eligible release, the package that matches this install's kind, OS and architecture. Its expected SHA-256 comes from the signed checksum list.
2. Toucan knows its install kind from a file the packaging scripts write into the app (`install-kind`): `windows-installer`, `windows-portable`, `macos-app` or `linux-tarball`. Without it (`.deb`, `.rpm`, MSIX, development builds) the install is notify only. A portable or tarball folder that holds anything besides Toucan is never replaced.
3. Downloading needs a click or the automatic setting. It shows progress and can be cancelled, in Settings and from the notice. It stops after 60 seconds without data, has no limit on the total time, uses only the listed GitHub hosts over HTTPS, and writes only to its own temporary folder. An interrupted download starts over.
4. A downloaded package is used only when `SHA256SUMS.txt.sig` verifies against the public key in the app, the checksum list names the package, and the file's SHA-256 matches. Otherwise it is deleted and the reason is logged and shown.
5. On macOS the staged app must also pass `codesign --verify --deep --strict`. Once Toucan is Developer ID signed (REL-02), the staged app must also carry Toucan's team ID. That check turns on with the first signed release and needs no other change.
6. Installing starts only after Toucan closes the normal way: unsaved changes are saved or kept as a recovery draft through the usual close prompts. If another Toucan from the same install is running, *Restart and install* asks the user to close it first. A normal quit skips the install, and the next start says so.
7. The new version replaces the old one in place. After *Restart and install* it starts with the project that was open; after a normal quit it stays closed. Settings, accounts, saved secrets, the translation memory, logs and recent projects are untouched (they live outside the app folder, see [install](../../install.md)).
8. If the replacement fails part-way, the old version stays in place or is put back, and the next start says what failed. For the Windows installer, a failed setup or self-check is reported, but the old version cannot be put back. The old copy and leftovers are removed after a good start.
9. After an update, the existing *Updated to Toucan x* notice appears, and `version-history.json` records the step and how it happened (`manual` or `updater`).
10. Installs that cannot update themselves never try to replace files. They say so in one line and offer *View release*.
11. Each step is logged under `Toucan.Update` (check, download, verify, start of the install, and its result on the next start), and the *Send Feedback* diagnostics include the last result.
12. The release workflow publishes `SHA256SUMS.txt.sig` with every release. It stops before creating a draft when the list is not signed or does not verify with the public key in the app.

## Not in scope

- Delta or patch updates, downloads without a click unless the user turns them on, and updates while Toucan is running.
- Updating plugins. There is no plugin feed, and plugins are [replaced by hand](../../plugins.md#updating-a-plugin). They are in the user's data folder, so an app update leaves them alone.
- Updating proofing data. [Language packs](../language-packs/design.md#catalog-and-updates) plan their own signed catalog for 1.1 and share the download check.
- Updating `.deb`/`.rpm` installs through an APT or DNF repository (1.x, with Flatpak and AppImage).
- Code signing on Windows and macOS (Authenticode, Developer ID and notarization). It waits for funding and is tracked as [REL-02](../../known-bugs.md#rel-02). The checksum signature above is Toucan's own key and costs nothing.
