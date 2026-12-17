---
title: "auto-update: tasks"
status: in-progress
progress: "2/7 phases complete; 3/4 phase 0 decisions"
updated: 2026-12-14
summary: "Work order for the updater in rc.2: release signing, download and verify, applying, settings and notices, a test-feed rehearsal, then rc.1 → rc.2 by hand and rc.2 → rc.3 automatically."
---
# Tasks: auto-update

Requirements: [requirements.md](requirements.md). Design: [design.md](design.md). Roadmap: RC2-21 in the [rc2 checklist](../../todos/future-roadmap.md#rc2-checklist-branch-releasev100-rc2).

Depends on RC2-01 (the release workflow starts) and RC2-13 (a release candidate follows the Preview channel). Each phase leaves the build green and lint clean.

Phases 1 to 4 are built before rc.2 is tagged. Ticked tasks were found in the code on 2026-12-14 ([what was decided](design.md#first-version)).

## Phase 0: decisions **(you)**
- [x] For each difference between the first version and the design: build it, or change the requirement. Decided 2026-12-14 (requirements, *Decisions*).
- [x] Confirm the move into rc.2 and the *Notify* default for rc.2 (requirements, *Decisions*). Confirmed 2026-12-12: rc.2 defaults to *Notify*, and installing is opt-in.
- [x] The private key for `update-public.pem` is stored as the `UPDATE_SIGNING_KEY` secret, with an offline copy. Confirmed by the maintainer 2026-12-14 and recorded in [release signing](../../release-signing.md#update-signing-key).
- [ ] Create a separate test key, accepted only by builds with `TOUCAN_UPDATE_FEED_ALLOWED`, and a fork or test repository to hold rehearsal releases.

## Phase 1: release side
- [x] `install-kind` in the Windows installer, portable ZIP, macOS app and Linux tarball, and `install-files` in the ZIP and tarball. The `.deb` and `.rpm` have neither.
- [x] `release.yml` signs `SHA256SUMS.txt`, verifies it with the shipped public key, and stops without the secret.
- [x] `installer.iss`: `AppMutex=ToucanAppMutex`, and Toucan creates it.
- [x] Check in the package jobs that each package holds the right `install-kind`, or none.

## Phase 2: download and verify (Core)
- [x] Package choice by kind and process architecture, refusing a version that is not newer.
- [x] Signature, checksum and size limit before a package is used.
- [x] Host list, also for redirects (R3).
- [x] Progress, a limit of 60 seconds without data instead of 30 minutes in total, and a reason for each failure (R3, R4).
- [x] Pass the key in, and write the download tests listed under *Testing* in the design. Covered by `UpdateDownloadTests`.

## Phase 3: apply
- [x] Script for the portable ZIP, tarball and macOS app: wait, check, unpack, self-check, swap, self-check, put back. Tested for the tarball.
- [x] Silent Windows setup into the same folder.
- [x] `UpdateResult`: written before closing and by both scripts, read on the next start (R8, R11).
- [x] Self-check after the Windows setup, with its result.
- [x] *Restart and install*: start again with the open project, also after a failure. Forget the restart when closing is cancelled (R7).
- [x] A second Toucan: ask on *Restart and install*, skip and report on a normal quit (R6).
- [x] Remove the old copy and leftovers after the main window opens, with the check on the path.
- [ ] Run the result and restart tests for the portable ZIP on Windows. The Unix cases pass, including rollback.

## Phase 4: settings, notices, diagnostics
- [x] The two switches, the channel, *Check for updates*, *Download and install* and *View release*.
- [x] Progress and *Cancel* in Settings and on the notice. *Restart and install* in both.
- [x] The line for installs that cannot update themselves (R10).
- [x] Messages on the next start for each result. `how: manual|updater` in version history. The last result in Send Feedback (R9, R11).
- [ ] Complete the headless UI tests for live progress, cancellation and another running copy. Cancelled close, notify-only installs and failure notices have coverage.
- [x] Translations for the new texts.
- [x] Docs: [install.md](../../install.md) *Updates* (restart, old copy, moving it back by hand), [user guide](../../user-guide.md) section 11, [known limitations](../../known-limitations.md) *Installing and updating*, the CHANGELOG under `[Unreleased]`, and the rc.2 section of the [1.0 release notes](../../release-notes/v1.0.0.md).

## Phase 5: rehearse before tagging rc.2
Uses the test feed (`TOUCAN_UPDATE_FEED`) on a fork, with releases built by the same `release.yml` and signed with the test key.
- [ ] Publish two test releases, `1.0.0-rc.2.1` and `1.0.0-rc.2.2` (they sort after rc.2 and before rc.3; the fork sets `Directory.Build.props` to match each tag), from the rc.2 branch.
- [ ] Update rc.2.1 → rc.2.2 on each kind: Windows installer, Windows portable, macOS arm64, macOS x64 (Intel machine or Rosetta), Linux x64 tarball, Linux arm64 tarball. Record `auto-update@<OS>` (`--notes "rehearsal, test feed"`).
- [ ] Failure drills: tampered package, wrong key, a `.sig` for another list, network cut mid-download, a refused redirect, a failing `--self-check` before and after the swap (inject with an env var in the test build), opening Toucan while the script runs, and a second copy running. Each one shows its reason.
- [ ] `.deb` and `.rpm` installs offer *View release* and change nothing.

## Phase 6: the real releases
- [ ] **rc.1 → rc.2 (by hand; rc.1 has no updater).** On each OS, install rc.1 from its release, use it (settings, an account with a saved token, a project with unsaved changes as a recovery draft), then install rc.2 the documented way. Check that everything is kept, that *Updated from 1.0.0-rc.1* appears, and that rc.1 on the Preview channel had announced rc.2. With a trusted plugin built for a preview API, rc.2 also says at startup that it no longer loads (RC2-23). Record `install-upgrade@<OS>` for the rc.2 commit (V1-45, with rc.1 as the previous release instead of 0.26.0, which shipped no packages).
- [ ] **rc.2 → rc.3 (automatic, first real run).** Tag rc.3 with this updater unchanged. Update on each kind from the published rc.2, and record `auto-update@<OS>` for the rc.3 commit.
- [ ] **(you)** After rc.3: choose the 1.0.0 default (*Notify* or *Install*), and whether `auto-update@<OS>` joins the required records in the [release checklist](../../release-checklist.md).
