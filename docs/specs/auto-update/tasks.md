---
title: "auto-update: tasks"
status: planned
progress: "0/7 phases; 1/3 phase 0 decisions"
updated: 2026-12-12
summary: "Work order for the updater in rc.2: release signing, install kind, download and verify, applying per OS, settings and notices, a test-feed rehearsal, then rc.1 → rc.2 by hand and rc.2 → rc.3 automatically."
---
# Tasks: auto-update

Requirements: [requirements.md](requirements.md). Design: [design.md](design.md). Roadmap: RC2-21 in the [rc2 checklist](../../todos/future-roadmap.md#rc2-checklist-branch-releasev100-rc2).

Depends on RC2-01 (the release workflow starts) and RC2-13 (a release candidate follows the Preview channel). Each phase leaves the build green and lint clean.

## Phase 0: decisions **(you)**
- [x] Confirm the move into rc.2 and the *Notify* default for rc.2 (requirements, *Decisions*). Confirmed 2026-12-12: rc.2 defaults to *Notify*, and *Download and install* is opt-in.
- [ ] Create the update signing key (ECDSA P-256). Store the private key as the `UPDATE_SIGNING_KEY` secret and keep an offline copy. Record who holds it in [release signing](../../release-signing.md).
- [ ] Create a separate test key, accepted only by builds with `TOUCAN_UPDATE_FEED_ALLOWED`, and a fork or test repository to hold rehearsal releases.

## Phase 1: release side
- [ ] Each packaging script writes `install-kind` (the table in design, *Install kind*). The `.deb`/`.rpm` payload lists include it.
- [ ] `release.yml` signs `SHA256SUMS.txt` into `SHA256SUMS.txt.sig`. `release_assets.py --require-signature` refuses a set without it. The draft job verifies the signature with the shipped public key.
- [ ] `installer.iss`: `AppMutex=ToucanAppMutex`. Fix the stale "fallback" comment (RC2-16) while there.
- [ ] Tests: `release_assets.py` with and without `.sig`; every package from a local build contains `install-kind`.

## Phase 2: check, download, verify (Core)
- [ ] `InstallKind` / `InstallInfo` with folder writability.
- [ ] `ParseReleases` keeps assets. `UpdatePackage.For` chooses the asset by kind and process architecture.
- [ ] `SignedChecksums` with built-in keys (`UpdateKeys.cs`), refusing a downgrade or an unlisted file.
- [ ] `UpdateDownloader`: host allow-list including redirects, size cap, `.part` resume, progress, cancel.
- [ ] `UpdateJournal` with atomic writes and the steps `downloaded`, `staged`, `ready`, `swapped`, `rolled-back`, `done`.
- [ ] Unit tests for each item listed under *Testing* in the design.

## Phase 3: apply per OS (desktop)
- [ ] `--finish-update <journal>` in `Program.cs`: wait for the process ID, swap, `--self-check`, roll back or start, clean `.previous-*` after the window opens.
- [ ] `FolderApplier` (portable ZIP, Linux tarball) and `MacAppApplier` (DMG mount, `ditto`, `codesign --verify`, team ID once builds are Developer ID signed, REL-02).
- [ ] `InstallerApplier`: the PowerShell waiter, silent Inno setup into the same folder, setup exit code into the journal.
- [ ] Toucan creates `ToucanAppMutex`. Before applying, check for other processes from the same install folder.
- [ ] On start, read the journal: finish a `swapped` step, undo a half-done one, show the result.
- [ ] Applier tests in temp folders: swap, rollback when self-check fails, and a crash at each step followed by a restart.

## Phase 4: settings, notices, diagnostics
- [ ] `AppOptions.UpdateMode` (Off / Notify / Install), migrated from `CheckForUpdatesOnStartup`.
- [ ] Settings → About: mode, channel, *Check now*, last check, *Install <version> and restart*.
- [ ] Notice actions: *Download and install* with progress and *Cancel*; *Install and restart* or *Next time*; package-command text for `.deb`/`.rpm`; the reason when a folder cannot be written.
- [ ] `Toucan.Update` log lines for each step. `version-history.json` `how: manual|updater`. The journal state in Send Feedback diagnostics.
- [ ] Headless UI tests: settings migration, the actions for each install kind, *Next time*.
- [ ] Docs: [install.md](../../install.md) *Updates*, [user guide](../../user-guide.md) section 11, [known limitations](../../known-limitations.md) *Installing and updating*, the CHANGELOG under `[Unreleased]`, and the rc.2 section of the [1.0 release notes](../../release-notes/v1.0.0.md).

## Phase 5: rehearse before tagging rc.2
Uses the test feed (`TOUCAN_UPDATE_FEED`) on a fork, with releases built by the same `release.yml` and signed with the test key.
- [ ] Publish two test releases, `1.0.0-rc.2.1` and `1.0.0-rc.2.2` (they sort after rc.2 and before rc.3; the fork sets `Directory.Build.props` to match each tag), from the rc.2 branch.
- [ ] Update rc.2.1 → rc.2.2 on each kind: Windows installer, Windows portable, macOS arm64, macOS x64 (Intel machine or Rosetta), Linux x64 tarball, Linux arm64 tarball. Record `auto-update@<OS>` (`--notes "rehearsal, test feed"`).
- [ ] Failure drills: tampered package, wrong key, a `.sig` that names another file, network cut mid-download, quitting during the swap, a failing `--self-check` (inject with an env var in the test build), and a second copy running.
- [ ] `.deb` and `.rpm` installs show the package command and change nothing.

## Phase 6: the real releases
- [ ] **rc.1 → rc.2 (by hand; rc.1 has no updater).** On each OS, install rc.1 from its release, use it (settings, an account with a saved token, a project with unsaved changes as a recovery draft), then install rc.2 the documented way. Check that everything is kept, that *Updated from 1.0.0-rc.1* appears, and that rc.1 on the Preview channel had announced rc.2. Record `install-upgrade@<OS>` for the rc.2 commit (V1-45, with rc.1 as the previous release instead of 0.26.0, which shipped no packages).
- [ ] **rc.2 → rc.3 (automatic, first real run).** Tag rc.3 with this updater unchanged. Update on each kind from the published rc.2, and record `auto-update@<OS>` for the rc.3 commit.
- [ ] **(you)** After rc.3: choose the 1.0.0 default (*Notify* or *Install*), and whether `auto-update@<OS>` joins the required records in the [release checklist](../../release-checklist.md).
