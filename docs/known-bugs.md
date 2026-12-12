---
title: "Known Issues & Unfinished Features"
status: active
updated: 2026-12-12
summary: "Open issues after 1.0.0-rc.1: the tag workflow is fixed but not yet run, RC 1 shipped a reduced package set; connectors, Source Control and platform acceptance."
---
# Known Issues & Unfinished Features

This file lists what is wrong *now*. Fixed bugs are not kept here: they are in [CHANGELOG.md](../CHANGELOG.md) (see [Where the old fixes went](#where-the-old-fixes-went)). When a bug is fixed, delete its row and section here and add a `### Fixed` line to the changelog `[Unreleased]` section. Planned work for an ID is linked from [the roadmap](todos/future-roadmap.md) (REL, APP, QA); the roadmap does not describe it again. The WPF app is gone from `main` (source: branch `legacy/wpf`), so nothing here is about WPF.

**How each issue was checked.** "Reproduced" means the case was run through the real load and save strategies and the output is quoted. "From code" means the cause was identified in the source without running the case. Run the same cases again before fixing, and turn each repro into a test in `tests/Toucan.Core.Tests/Formats/`.

## Open issues

| ID | Severity | Area | Problem | Checked |
|----|----------|------|---------|---------|
| [REL-01](#rel-01) | Medium | Release | Tag-triggered release workflow failed to start for `v1.0.0-rc.1`; RC 1 shipped without the installer, `.deb`/`.rpm` and arm64 tarball | From the GitHub run |
| [REL-02](#rel-02) | Low | Release | Windows and macOS builds are not code-signed; waits for funding, not part of the RCs or 1.0 | From docs, scripts and workflow |
| [REL-04](#rel-04) | Low | Release | Windows installer is built by the release workflow, which has not run yet; it is unsigned for 1.0 | From workflow |
| [APP-01](#app-01) | Low | App | Source Control panel does not exist | Reproduced |
| [APP-05](#app-05) | Medium | Integration | External connector and connection lifecycle acceptance remains unverified | From code and available environment |
| [APP-07](#app-07) | Medium | Updates | A release candidate on the default Stable channel is never told about the next release candidate | From code |
| [APP-08](#app-08) | Medium | Dialogs | Asking for a dialog that is already open drops the new request's arguments, so *Report…* on an error while Send Feedback is open loses the report | From code |
| [APP-09](#app-09) | Low | Compare | Starting, changing or stopping Compare with Folder writes `toucan.tproj` at once, with any other unsaved project settings, and does not catch write errors | From code |
| APP-06 | Medium | Sources | `toucan sources status` shows no failed or unclear pushes for services that store whole files (Crowdin), because those pushes are not journaled | Reproduced |
| [QA-03](#qa-03) | Medium | Release acceptance | No test record covers `main` since the RC 1 merges; packaged, keyring and screen-reader hand checks not recorded yet | Recorded by maintainer |
| [QA-04](#qa-04) | Low | Release acceptance | AI providers tested against stubbed HTTP only; no live-service run recorded | From tests |
| [QA-02](#qa-02) | Low | Perf | Projects above the supported 20,000 translations are slow, and saving 100,000 can run out of memory | Reproduced |

Severity: **High** loses or corrupts user data; **Medium** gives wrong results or blocks a release goal; **Low** is a gap or a cosmetic problem; **Info** is a known unknown.

Suggested order for rc2: REL-01 first (the rc2 tag depends on it; the workflow fix is in, the first run is not), then QA-03 test records on the rc2 commit, then the rest. The rc2 task list is in the [roadmap](todos/future-roadmap.md#rc2-checklist-branch-releasev100-rc2).

---

## Format bugs

None are tracked. What each format keeps and drops on save is in [formats.md](formats.md); the tests that guard it are `FormatFidelityFixtureTests`, `FormatStabilityTests`, `FormatBugRegressionTests` and `YamlFidelityTests` in `tests/Toucan.Core.Tests/Formats/`.

---

## Migration

---

## Release and distribution

<a id="rel-01"></a>
### REL-01: Tag-triggered release not run yet

- **Severity:** Medium (blocks rc2) · **Checked:** `.github/workflows/release.yml` and the GitHub run for `v1.0.0-rc.1` (2026-12-12).
- **rc.1 result (2026-12-11):** the `v1.0.0-rc.1` tag was pushed at `e0c9dbc` and the Release run ([48795570611](https://github.com/rasyidf/Toucan/actions/runs/48795570611)) ended in `startup_failure` after 2 s, before any job ran. Likely cause, from the workflow files: release.yml's `test` job calls `ci.yml` as a reusable workflow with the top-level `permissions: contents: read`, and `ci.yml`'s `release_packages` attach job asks for `contents: write`. GitHub refuses a called workflow that asks for more than its caller grants, even for a job that would be skipped. Even with that fixed, `verify` would have failed: `e0c9dbc` has no test records (`check-evidence.py --only-tests` lists all three as missing). The published RC 1 was instead assembled with `ci.yml`'s `release_packages` path. It has the portable ZIP, a `linux-x64` tarball, both DMGs, `build-provenance.json` and `SHA256SUMS.txt`, but no Windows installer, no `.deb`/`.rpm` and no `linux-arm64` tarball. So the CHANGELOG's *Installers and Linux packages* entry and [install.md](install.md) describe packages that RC 1 does not have.
- **Fix direction (rc2):** done on `release/v1.0.0-rc2` (2026-12-12): the `release_packages` path and its attach job were removed from `ci.yml`, so the called workflow no longer asks for `contents: write` (RC2-01, RC2-02). `actionlint` reports no permission problem; not yet proven by a real run. Left: record test evidence on the rc2 commit, then tag `v1.0.0-rc.2`; this issue closes when that run builds the full set.
- **Original state:** pushing a tag `v<version>` checks the tag against `Directory.Build.props` and the evidence records, runs the CI test matrix, builds the Windows ZIP and installer, Linux `.tar.gz`, `.deb` and `.rpm` (x64 and arm64) and macOS DMGs (arm64 and x64), runs `--self-check` on each (the Windows installer and the `.deb` are installed, checked and removed), and attaches everything with `SHA256SUMS.txt` to a draft release. It has not run on GitHub yet. `packaging/build-linux-packages.sh` was run on 2026-11-26 in a .NET SDK container (arm64 host): all six Linux packages build, and the arm64 `.deb` and `.rpm` install on clean Ubuntu 24.04 and Fedora 41, pass `toucan --self-check` and remove cleanly. x64 packages were built but not run there.
- **Fix direction:** push a release-candidate tag (`v1.0.0-rc.1`) once the test records exist, and fix what the first run finds.

<a id="rel-02"></a>
### REL-02: Windows and macOS builds are not code-signed (needs funding)

- **Severity:** Low · **Not a 1.0 or RC item** (decided 2026-12-12) · **Checked:** `packaging/build-macos-app.sh`, `release.yml`, [release signing](release-signing.md).
- **State:** macOS builds are ad-hoc signed and not notarized. Windows builds (installer and portable ZIP) have no Authenticode signature. The scripts and the workflow can already sign macOS builds when a Developer ID and a notary key exist, and Windows signing can be added to the `package-windows` job without changing the packages.
- **Impact:** on first start, macOS asks the user to allow the app once (*System Settings → Privacy & Security → Open Anyway*), and Windows SmartScreen asks once per version (*More info → Run anyway*). [install.md](install.md) shows both. Downloads can be checked against `SHA256SUMS.txt`, and from rc.2 the updater checks a signed checksum list ([auto-update](specs/auto-update/requirements.md)), which costs nothing.
- **Why it waits:** Toucan is free and open source. Both kinds of signing cost money every year: the Apple Developer Program for macOS, and a code-signing certificate or signing service for Windows. They also need someone to own the accounts and renewals. That needs stable users and paid support or sponsorship first.
- **Fix direction (after 1.0, when funded):**
  - macOS: join the Apple Developer Program and add the secrets in [release signing](release-signing.md); the workflow then signs, notarizes and checks Gatekeeper.
  - Windows: a code-signing certificate, a cloud signing service, or a free open-source signing programme if Toucan qualifies (worth checking first), added to the `package-windows` job.
  - Then bring back the `gatekeeper@macOS` record in the [release checklist](release-checklist.md).
- **Tracking:** this entry, and the GitHub issue once opened. It is not in the RC checklists or the v1.0 gates.

<a id="rel-04"></a>
### REL-04: Windows installer not built by CI yet

- **Severity:** Low · **Checked:** release workflow and `packaging/installer.iss`.
- **State:** the release workflow builds the Inno Setup installer next to the portable ZIP, installs it silently, runs `--self-check` and uninstalls it. It is unsigned ([REL-02](#rel-02)), so SmartScreen asks once; [install.md](install.md) shows the steps. MSIX is not part of releases.
- **Fix direction:** confirm on the first release-candidate run; record `install-upgrade@Windows` by hand.
- **rc.1:** not built. The release run failed to start (REL-01), and the manual `release_packages` path (removed in rc.2) built only the portable ZIP.

---

## App gaps

<a id="app-01"></a>
### APP-01: Source Control panel does not exist

The Dictionary panel is implemented. A Source Control panel and Git workflow remain planned after v1.0. See the [roadmap](todos/future-roadmap.md#git-integration-fg-06).

---

<a id="app-05"></a>
### APP-05: External connector acceptance

**Release decision (v0.25):** not a blocker. No v0.25 workflow depends on an external connector, and the release notes make no connector or online-sync claim.

Toolbar contributions now render and follow registry state. Core connection activation exists, and the Sources panel and `toucan sources` manage connections. The Crowdin connector has run live on the CLI; its desktop flow has not. Package-only desktop/CLI acceptance still requires testing with the external connector. See the [acceptance record](specs/editor-comfort/acceptance.md).

<a id="app-07"></a>
### APP-07: Release candidates miss the next release candidate

- **Severity:** Medium for the RC phase · **Checked:** `AppOptions.UpdateChannel` defaults to `Stable` (`Toucan.Core/Options/AppOptions.cs:26`); `UpdateService.Pick` and `FindFix` leave out pre-releases unless the channel is Preview (2026-12-12).
- **Impact:** RC 1 testers on the default channel are not told about rc2 or about crash fixes in it. They hear only about 1.0.0.
- **Fix direction:** part of the [auto-update design](specs/auto-update/design.md#settings-and-notices) (RC2-13). Treat a running pre-release as the Preview channel, at least until a final release exists. Ship this in rc2, since rc.1 installs can't learn about rc2 anyway; say in the rc2 notes that RC 1 testers must update by hand.

<a id="app-08"></a>
### APP-08: An open dialog ignores a second request's arguments

- **Severity:** Medium · **Checked:** `DialogManager.cs:58-63` returns the open dialog's task when the identity matches; `DialogService.ShowFeedbackAsync` uses the fixed identity `nameof(ShowFeedbackAsync)` (2026-12-12).
- **Impact:** with Send Feedback open, *Report…* on an unexpected error brings the open form forward. The error text, crash signature and the *reported* callback are dropped, so the crash is offered again on the next start. The same applies to Options with a start page, Provider settings with a project path, Pre-translate with its view model, Add connection, Open from service and Accounts.
- **Fix direction:** include the arguments in the identity where they matter (the signature for feedback). Otherwise, hand the new arguments to the open dialog (switch its page or fill in the report). Add a `DialogBlockingTests` case.

<a id="app-09"></a>
### APP-09: Compare with Folder saves the project file on its own

- **Severity:** Low · **Checked:** `MainWindowViewModel.Compare.cs:51` and `:172` call `ProjectSettings.Save()` (2026-12-12).
- **Impact:** other unsaved project settings, and languages found by the folder rescan, are written with it. A folder opened without `toucan.tproj` gets one. An unwritable folder throws out of the command.
- **Fix direction:** mark the settings dirty and save with the project, or save only the `compare` block, inside a try/catch that reports the error.

## Quality

<a id="qa-03"></a>
### QA-03: Native and supported-platform acceptance

Windows headless tests cover a 100-target keyboard session, paging, save/reopen, light/dark layouts, narrow windows, RTL and generated restrictions. Native Windows input, screen-reader announcements and text scaling were checked on a separate Windows machine; that evidence is not stored in this repository, and the compatibility M7c rows should be updated from it. The 2026-10-25 readiness review records macOS/Linux testing as assumed passed, without execution artifacts. See the [acceptance record](specs/editor-comfort/acceptance.md). Since 2026-11-26 results become committed records: run `tools/record-evidence.sh tests` (or `pwsh tools/record-evidence.ps1 tests`) and the hand checks on each machine, and `tools/check-evidence.py` shows what is missing (see the [release checklist](release-checklist.md)). Automated test records pass on all three OSes for the current commit (2026-11-27: macOS, Windows 11 native, Ubuntu 24.04 under WSL). The hand checks (packaged flow, install/upgrade, keyring, screen readers) are still to be recorded; WSL does not count for those. As of 2026-12-12 no test record covers `main`: the newest are for `3ae75aa` and earlier, and the RC 1 merges changed code since, so `check-evidence.py --only-tests` lists all three as missing.


<a id="qa-04"></a>
### QA-04: AI not tested against live services

- **Severity:** Low · **Checked:** `AiIntegrationTests` and `DeepLProviderTests` use a stub `HttpMessageHandler` and clear `ANTHROPIC_API_KEY`, `OPENAI_API_KEY` and `GEMINI_API_KEY`. No run against a real provider is recorded for v0.25.
- **Impact:** a provider API change, such as a renamed model or a new response shape, would show up only for users. No data is at risk: AI is optional, every result opens in a preview, is applied only when accepted, and can be undone.
- **Release decision (v0.25):** not a blocker. The release notes label AI features preview.
- **Fix direction:** an opt-in test run with real keys from CI secrets, recording one translation, one analysis and one re-translation per provider.

<a id="qa-02"></a>
### QA-02: Large projects are over the performance budgets

- **Severity:** Medium · **Checked:** `PerformanceProfileTests` in Release on a MacBook Air M1, 8 GB (2026-11-26); numbers in [performance](performance.md).
- **State:** budgets hold for opening up to about 2,000 keys × 10 languages; text search is over 200 ms from 1,000 keys. At 10,000 keys × 10 languages: opening 10.6 s, search about 0.8 s, each edit 2.2 s, saving one file 13.5 s, and saving all ten files ran out of memory. Typing stays responsive during saves up to 4,000 keys.
- **Release decision (1.0):** the supported scale is 20,000 translations, where every budget holds; larger projects open with a notice. Documented in [performance](performance.md).
- **Fix direction (1.x):** build editor cards only for the shown page, validate edits incrementally instead of re-validating the project, and find what the desktop save holds on to.

---

## Where the old fixes went

The earlier version of this file kept tables of fixed bugs (B1 to B11 and the v0.14 to v0.16 sets). All of them are already in [CHANGELOG.md](../CHANGELOG.md), so the tables were removed here.

| Old ID | What was fixed | Changelog entry |
|--------|----------------|-----------------|
| B1 | DiffMergeEngine merged items stayed dirty | 0.17.1 |
| B2 | AutoSaveService crash when disposed during a save | 0.17.1 |
| B3 | Double `DirtyStateChanged` (TOCTOU) | 0.17.1 |
| B4 | External reload updated UI collections off the UI thread | 0.17.1 |
| B5 | iOS `.strings` `\\n` corrupted | 0.17.1 |
| B6 | Java `.properties` line continuations truncated values | 0.17.1 |
| B7 to B11 | WPF-only UI fixes (Issues grouping, Search panel sizing, Source Code panel, Explorer foreground, status bar clicks) | 0.17.2 |
| QA-01 | Missing regression tests for B1 to B6 and the format edge cases | v0.24.0 (`Qa01RegressionTests`, `FormatFidelityFixtureTests`, `FormatStabilityTests`) |
| FMT-05 to FMT-09 | RESX language detection, XLIFF save losing source/notes/state, ARB metadata and region locales, YAML flat keys and `__self` | v0.24.0 |
| v0.14.1 to v0.16.1 | Earlier bug batches | 0.14.1, 0.14.2, 0.15.0, 0.16.1 |

B7 to B11 were fixed in the WPF app. Whether the Avalonia app has the same problems was not checked in this audit.
