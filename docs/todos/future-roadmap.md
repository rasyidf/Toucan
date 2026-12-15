---
title: "Toucan roadmap: 1.0 and after"
status: in-progress
progress: "rc2: 14/29 tasks; 1/8 v1 gates; 46 tasks after 1.0"
updated: 2026-12-12
summary: "Open work only: the eight v1.0 gates, the rc2 checklist (unfinished rc.1 items plus the rc.1 audit) and the plan after 1.0. History up to rc.1 is archived."
---
# Toucan roadmap: 1.0 and after

## Product goal

Open a localization project, understand what needs work, translate with context, review confidently, and save or synchronize without losing information. Local files remain a first-class workflow; online connections are optional.

Toucan is in its 1.0 release candidates. Each candidate fixes what the previous one found until every gate below is closed; then 1.0.0 is tagged. Versions describe the intended sequence, not dates or a promise to ship unfinished work. Do not move unresolved safety work past 1.0 merely to keep the schedule.

## Maintaining this roadmap

This file lists open work for 1.0 and after. Release history up to 1.0.0-rc.1 is in the [roadmap history](../archive/roadmap-v0.21-to-rc1.md). In the current candidate's checklist, closed items stay ticked until that candidate is tagged. Then they move to the history file, and unfinished items carry over to the next candidate's checklist with their IDs. Elsewhere, remove shipped tasks instead of ticking them. Add user-visible changes to `CHANGELOG.md` under `[Unreleased]`, lasting capabilities to [completed-features.md](../completed-features.md), and remove resolved issues from [known-bugs.md](../known-bugs.md). Then follow the [release checklist](../release-checklist.md#each-release-candidate-step-by-step) for the generated pages.

Existing bugs are linked by ID instead of duplicated here. Gates describe acceptance criteria; checkboxes describe work.

## v1.0 release gates

Version 1.0 ships only when every gate below is checked. Feature work is frozen: from here only correctness, contracts, distribution, verification and release work lands; everything else is 1.x (see [Future plan](#future-plan-after-v10)). Tasks finished for rc.1 are in the [roadmap history](../archive/roadmap-v0.21-to-rc1.md#v1-checklist-done-in-100-rc1).

- [x] **G1 Formats.** Every format advertised as editable preserves its documented semantics and metadata; unsupported constructs have safe, visible handling. Done in rc.1 (V1-10 to V1-12). Open: RC2-18 (generated format table).
- [ ] **G2 Recovery.** Failed saves, crashes and interrupted synchronization preserve recoverable work and accurate pending state. Done in rc.1: V1-13, V1-15. Open: V1-14, RC2-15.
- [ ] **G3 Connectors.** Stable online connectors handle concurrency, permissions, partial success and retry/recovery; preview connectors are clearly identified. Done in rc.1: V1-15, V1-16 (Crowdin ships as preview). Open: none; tick when reviewed.
- [x] **G4 Contracts.** Plugin API, project, account, sync-state and source-protocol contracts are frozen, with a written migration and downgrade policy and migration tests from every released preview. Done in rc.1: V1-20 to V1-27; in rc.2: RC2-20 (plugin API renumbered to 1.0).
- [ ] **G5 Evidence.** Daily editing and review workflows pass automated and packaged-build checks on Windows, macOS and Linux, each backed by a machine-readable record for the release commit. Done in rc.1: V1-30 to V1-32. Open: V1-60, RC2-05, RC2-12, RC2-17.
- [ ] **G6 Distribution.** Installation, update discovery, upgrade, uninstall and settings preservation are tested and documented per OS. Done in rc.1: V1-43, V1-44, V1-46. Open: V1-40, V1-42, V1-45, RC2-01, RC2-02, RC2-08, RC2-13, RC2-16, RC2-21.
- [ ] **G7 Performance and accessibility.** Both have recorded verification; budgets are met or the supported scale is narrowed and published. Done in rc.1: V1-50, V1-51. Open: V1-52.
- [ ] **G8 Release.** A release candidate is published, known limitations are published, and no release-blocking issue remains. Done in rc.1: V1-61, RC 1 published. Open: V1-62, RC2-03 to RC2-19 as they apply.

Items marked **(you)** need the maintainer: a product decision, an account, money, a write to a real external service, or a run on a machine other than the macOS dev machine. Work stops at those items and asks.

### rc2 checklist (branch `release/v1.0.0-rc2`)

What rc2 needs before `v1.0.0-rc.2` is tagged. Closed items stay ticked until then.

#### Carried over from rc.1

Unfinished items from the v1 checklist keep their IDs. V1-41 (macOS signing and notarization) left the RCs on 2026-12-12: code signing for both OSes waits for funding ([REL-02](../known-bugs.md#rel-02)) and is in the [plan after 1.0](#updates-and-platform-integration); the finished ones are in the [roadmap history](../archive/roadmap-v0.21-to-rc1.md#v1-checklist-done-in-100-rc1).

- [ ] V1-14 Find and fix the intermittent `EditorLayoutTests` failure at width 1280, dark theme. Record the cause, not a retry. Not reproduced on the macOS dev machine (2026-11-25): 25 isolated runs, 10 runs under load, 6 full desktop-suite runs and 3 whole-solution runs all passed. The test's assertions now report window size, theme, card width and classes and each box's width, so the next failure records its cause. Fixed on the way: `CommandRegistryTests.ProgressAndCompletionAreRaised`, which did fail under load (late progress after completion). **(you)** Which machine showed the failure, and is its output still available?
- [ ] V1-40 Tag-triggered release workflow: version check against the tag, build all packages, `SHA256SUMS`, packaged smoke test per OS, draft release with assets. Closes REL-01. Written: `.github/workflows/release.yml` (tag = version, evidence check, CI matrix, packages, `--self-check` on each, Windows installer and `.deb` installed and removed, `tools/release_assets.py` checks the set and writes checksums, draft release). Not run yet: needs a release-candidate tag. Prepared 2026-11-27: version `1.0.0-rc.1`; the macOS app, DMG and release-asset check pass locally with it; the `.deb` uses `1.0.0~rc.1` inside so 1.0.0 upgrades it; release notes link into the tagged tree. The tag waits for the Windows and Linux test records of the RC commit. rc.1 (2026-12-11): the tag was pushed at `e0c9dbc`, which has no test records, and the run ended in `startup_failure`. RC 1 was published from `ci.yml`'s `release_packages` path without the installer, `.deb`/`.rpm` or arm64 tarball. Follow-up is RC2-01 and RC2-02, and REL-01 in [known issues](../known-bugs.md).
- [ ] V1-42 Windows installer from `packaging/installer.iss`, built in the release workflow next to the portable zip. Closes REL-04. Unsigned; code signing is REL-02, after 1.0. Built, installed, self-checked and uninstalled in the release workflow (not run yet).
- [ ] V1-45 Install, upgrade from the previous release (rc.1, since 0.26.0 shipped no packages; see [auto-update tasks](../specs/auto-update/tasks.md#phase-6-the-real-releases)), uninstall and settings/accounts/secrets survival tested per OS on packaged builds, recorded with V1-31.
- [ ] V1-52 Content-sources task 5.8: keyboard, screen reader and visual review of the Sources panel, accounts, add-connection, plan, conflict and open-from-service screens. VoiceOver on macOS here; **(you)** Narrator/NVDA on Windows and Orca on Linux, recorded with V1-31. Automated part done: `EverySourcesScreenIsNamedAndReachableByKeyboard` checks every control on the Sources panel, the six wizard pages, Accounts and the three plan tabs; it found unnamed switches, now named by their settings row for the whole app. Screen-reader runs still to do.
- [ ] V1-60 Packaged full flow on each OS (open, edit, validate, review, save/sync, close, reopen), recorded per OS for the RC commit.
- [ ] V1-62 **(you)** approve publishing each RC (rc.1 published 2026-12-11); resolve release-blocking feedback; close G1 to G8 here and in known-bugs.md and CHANGELOG.md.

#### Found in the rc.1 audit

Found in the 2026-12-12 audit of `main` at `ee9690d` after RC 1. At that audit: build clean, 2,617 tests pass with 4 opt-in tests skipped (live Crowdin ×2, the external connector gate, the performance profile). `dotnet format --verify-no-changes` and `ruff` fail (RC2-05), and CI runs neither.

- [x] RC2-01 Make `release.yml` start: the `test` job called `ci.yml`, whose attach job asked for `contents: write` while the caller grants `contents: read`, so GitHub refused the rc.1 run at startup (REL-01). Fixed 2026-12-12 by removing the attach job (RC2-02). `actionlint` 1.7.7 reports no permission problem; its other findings were fixed (an `rpm | grep -q` pipe race, a deliberate word split now annotated, and `macos-15-intel`, a GitHub runner it does not know yet, listed in `.github/actionlint.yaml`). Not re-linted after those fixes; the real check is the rc.2 run.
- [x] RC2-02 Retire `ci.yml`'s `release_packages` path (removed with its `package` and `attach-draft` jobs, `tools/attach-draft-packages.py` and its test) and rewrite the `packaging/README.md` section as *When a release run fails* (REL-05, closed 2026-12-12).
- [x] RC2-03 Cut `CHANGELOG.md`: everything now under `[Unreleased]` shipped in `v1.0.0-rc.1` (the tag on GitHub is `e0c9dbc`), so move it to `## [1.0.0-rc.1] - 2026-12-11` and start a new `[Unreleased]` with the icon refresh (`ee9690d`) and the rc2 fixes. Add entries for `957a482` (issue bullets, connection icons, editing guide) and `c55ff0d` (Resources and Spelling settings as cards). Then make *Installers and Linux packages* match what RC 1 actually shipped. Done 2026-12-12: `[1.0.0-rc.1] - 2026-12-11` cut, `[Unreleased]` holds the icon refresh, the two missing entries added, and the packages entry says what RC 1 shipped.
- [x] RC2-04 Write release notes for 0.26.0 and 1.0.0-rc.x in `docs/release-notes/` (only v0.24.0 and v0.25.0 exist), and add a line to [install.md](../install.md) saying which packages each RC has. Done 2026-12-12: `docs/release-notes/v0.26.0.md` and `v1.0.0.md` (one page for the 1.0 line, with a section per candidate and a downloads table), and an RC note in install.md. Add the rc.2 section when it is tagged.
- [x] RC2-05 Make lint pass and keep it passing. Done 2026-12-12: `dotnet format` applied to the whole solution in one formatting-only commit (130 files, listed in `.git-blame-ignore-revs`; the audit's 39 errors were only the first ones reported), CA1034 fixed in `ReferenceServer.cs`, and the 50 `ruff` findings in `tools/` fixed (ruff 0.17.6 defaults). `ci.yml` has a *Format and lint* job running `dotnet format --verify-no-changes` and `ruff check tools` with ruff pinned; CONTRIBUTING says how to run both.
- [x] RC2-06 Clear build warnings. Done 2026-12-12: `PlaceholderText` replaces the obsolete `Watermark` in `AddConnectionDialog.axaml`; AVLN3001 for `MainWindow.axaml` is suppressed with Avalonia's own key, `avalonia_xaml_diagnostic.AVLN3001.severity`, scoped to that file (the old `dotnet_diagnostic` lines under `[*.cs]` never applied). The build has 0 warnings.
- [x] RC2-07 Settings → About and *Copy version* show the full version with its pre-release label (`UpdateService.CurrentVersion`). The `Version`-typed `Pick` and `CheckAsync` overloads that dropped the label are removed. Done 2026-12-12, with a test against `Directory.Build.props`.
- [ ] RC2-08 Icons after the refresh: the macOS `.icns` has no 512pt@2x (1024 px) slot because `AppIcon.macOS.png` is 512 px; Linux installs only a 256 px PNG (add the `assets/toucan-*.svg` as `scalable/apps/toucan.svg`); `docs/assets/favicon.ico` holds only 16 and 32 px.
- [x] RC2-09 Regenerate the site: `docs/changelog.html`, `completed-features.html` and `visual-review.html` are older than their Markdown, and `docs/component-gallery.html` is missing although `tools/site_links.py` lists it (`python3 tools/build-docs.py`, `python3 tools/generate-changelog.py`). Done 2026-12-12; run both again after RC2-03.
- [x] RC2-10 Stale docs: `CONTRIBUTING.md:36–40` (workflows "become available once on main", "manual-only"), `docs/branding.md:139` (WPF v0.17 UI identity) and `:209` (AI "planned"), `docs/translator-guide.md:82` (link target `(...)`) and `:89` (ICU checks "planned for v0.25"), `docs/plugins.md:42,71` (sample references Abstractions 1.0.0 / API 1.0, current is 1.3), `docs/windows-ui-review.md:29` (links to an ignored build folder). Done 2026-12-12. The translator-guide `(...)` was a code sample, not a link. The plugin sample's 1.0.0 is deliberate (it loads on every 1.x host); the guide now says when to use 1.3.
- [ ] RC2-11 Close the dialog-management manual check on macOS (Stage Manager, two copies open) and mark the spec done.
- [x] RC2-13 Release candidates hear about the next release candidate (APP-07, closed). Done 2026-12-12: `AppOptions.UpdateChannelChosen` is set only when the user changes the channel in Settings; until then a running pre-release checks Preview (`UpdateService.EffectiveChannel`) for the startup check and the crash-fix lookup, and Settings shows the channel in use. rc.1 settings files read as not chosen. Part of the [auto-update design](../specs/auto-update/design.md#settings-and-notices).
- [x] RC2-14 A second request for an open dialog keeps its arguments (APP-08, closed). Done 2026-12-12: a crash or error report is its own Send Feedback identity (by signature), so *Report…* opens a second form with the error instead of dropping it; Settings asked for again switches to the requested page; Provider settings are keyed by project path. Dialogs built from a caller's view model (Pre-translate, Add connection, Open from service, Accounts) keep the spec's rule: the duplicate request gets the open dialog's result.
- [x] RC2-15 Compare with Folder no longer writes the whole `toucan.tproj` (APP-09, closed). Done 2026-12-12: `ProjectSettings.SaveCompareLink` writes only the `compare` block of an existing file, other unsaved settings stay unsaved, a folder without a project file does not get one (the link is kept in memory and written with the next project save), and a write error goes to the status bar and the log. Taking text that needs a language that cannot be added now says so. A card's refresh looks up only its own keys in the compared project.
- [ ] RC2-16 Packaging leftovers. Done 2026-12-12: MSIX version from a pre-release (REL-06, now `1.0.0.0` with a four-number check), stale "fallback" comment at `installer.iss:5`. Left: the in-app Linux desktop entry (`FileAssociationService.cs`) differs from `packaging/linux/toucan.desktop` (comment, categories, `%f` vs `%F`, a second MIME file) and does not refresh the icon cache; `Toucan.Avalonia/Assets/toucan.png` and `toucan-canopy-light.png` (about 2.2 MB) are unused but embedded by `Assets\**`.
- [x] RC2-17 Tests that returned early now use `Assert.SkipWhen`/`SkipUnless` and report as skipped (`UnitTests` key file mode, `SaveRecoveryTests` permission error, `SecureStorageKeyStoreTests` Keychain round trip); `ExternalConnectorGateTests` names APP-05 instead of the v0.23 gate. Done 2026-12-12.
- [ ] RC2-18 `formats.md` is generated from the format strategies (`FormatSupportTests`, no drift on 2026-12-12), but the namespaced JSON row mixes the two save paths. It says *Edits in place*, yet lists *Key order is sorted on save* and *null values are dropped*, which hold only for the full rewrite. Its *Versions* column names only `locales/<lang>/` and not the `en/common.json`, `common.en.json` or namespace-folder layouts that rc.1 opens. Fix the strategy's metadata and regenerate with `TOUCAN_UPDATE_DOCS=1`; do not edit the table by hand.
- [ ] RC2-19 User-facing docs for 1.0 features: the user guide now covers Compare with Folder, content sources, updates, feedback and logs (2026-12-12). Still to do: a translator-guide section on Compare with Folder for vendor language packs, and screenshots for the guides once the rc.2 UI is final.
- [x] RC2-20 **Plugin API restarts at 1.0** (decided 2026-12-12). The 0.23–0.26 previews numbered the API 1.1 to 1.3, but no stable release shipped them, so 1.0 ships the whole surface as plugin API 1.0. Done 2026-12-12: `PluginApi.Current` is 1.0, and `Toucan.Plugins.Abstractions` and `Toucan.Plugins.Testing` are 1.0.0 (`docs/api/` regenerated). The 1.3 gates are gone, so every plugin sees `NeedsReview`. A manifest that declares `1.1`, `1.2` or `1.3` is refused with a rebuild message (`PluginApi.IsPreviewNumbering`), separate from the "newer than this Toucan" message. The samples, the Crowdin connector and the tests declare `1.0`. The frozen M0 plugin (manifest 1.1, built against Abstractions 1.1.0.0) is now the refusal fixture: changing only its manifest still fails to load, so preview plugins really need a rebuild. **(you)** The external connector gate (`TOUCAN_EXTERNAL_CONNECTOR_DIST`) needs a connector rebuilt against 1.0.
- [ ] RC2-21 **Auto-update** (decided 2026-12-12: moved from after 1.0 into rc.2). Download, verify against a signed `SHA256SUMS.txt` and install a newer release for the Windows installer, portable ZIP, macOS app and Linux tarball; `.deb`/`.rpm` stay notify only. rc.1 has no updater, so rc.1 → rc.2 is a manual upgrade check (V1-45), and rc.2 → rc.3 is the first automatic update. Spec: [auto-update](../specs/auto-update/requirements.md), [design](../specs/auto-update/design.md), [tasks](../specs/auto-update/tasks.md). Needs RC2-01 and RC2-13 first. rc.2 default confirmed 2026-12-12: *Notify*, installing opt-in. **(you)** Signing keys (spec phase 0), and the 1.0.0 default after rc.3.
- [x] RC2-22 Ship 1.0.0 without code signing (REL-02). `release.yml` no longer fails a final release without the macOS signing secrets; it signs when they exist and writes the signing status to the run summary. `tools/check-evidence.py` no longer requires `gatekeeper@macOS:packaged` (pass it with `--require`). Done 2026-12-12; `check-evidence.py` has no test file to update.
- [ ] RC2-12 Record `tests@macOS`, `tests@Windows` and `tests@Linux` on the rc2 commit: no record covers `main` since the RC 1 merges. Then tag `v1.0.0-rc.2` and let `release.yml` build the full package set.

Not v1: QA-04 (AI stays labelled preview and is listed in [known limitations](../known-limitations.md)), APP-01, and everything under [Future plan](#future-plan-after-v10).

## Future plan: after v1.0

These remain visible backlog items, not prerequisites for the first stable release.

### Additional sources and synchronization

- [ ] Add remaining Crowdin, Lokalise, Phrase, and Transifex adapters after the first connector proves the contracts.
- [ ] Add optional scheduled refresh, delta reads, and automatic background synchronization with the same conflict and recovery guarantees.
- [ ] Add declarative custom REST source mappings if recurring integration needs justify them.

### Toucan 1.1

FG-17, FG-18 and FG-19 are planned together. The [1.1 overview](../specs/toucan-1.1.md) has the shared rules and the [order of work](../specs/toucan-1.1.md#work-order).

### Structure tools for 1.1 (FG-17)

Requested 2026-12-12 for v1, planned for 1.1 because of the 1.0 feature freeze. Spec: [requirements](../specs/structure-tools/requirements.md), [design](../specs/structure-tools/design.md), [tasks](../specs/structure-tools/tasks.md).

- [ ] Plan engine: one preview, conflict choices and a single undo step for every structure change, shared with the CLI.
- [ ] Keys: bulk add (list or TSV, or missing keys from the source scanner), merge, split, rename by pattern, convert key style.
- [ ] Namespaces: move a subtree, merge, split, flatten and nest, add several, including namespace files.
- [ ] Packages and projects: move keys between packages, merge and split packages, merge another project in, extract part of a project to a new one.
- [ ] Rename map export for codemods, and `toucan keys|namespaces|packages|project` CLI verbs with `--dry-run`.

### Analyzer for 1.1 (FG-18)

Requested 2026-12-14. Spec: [requirements](../specs/analyzer/requirements.md), [design](../specs/analyzer/design.md), [tasks](../specs/analyzer/tasks.md).

- [ ] One engine and one finding per mistake on every surface, with a parser that knows the project's placeholder syntax.
- [ ] *Fix & Verify*: apply one fix and go to the next, or apply all safe ones, each checked again. Safe fixes in the CLI too.
- [ ] Language rules from data instead of code ([FG-19](#language-packs-for-11-fg-19)), and rule options, overrides and suppressions in `.toucan/analysis.json`.
- [ ] Custom analyzers in plugins, with the same options, positions and fixes as the built-in ones, and test support for authors.
- [ ] File style resolved and applied apart from loading and saving: `toucan lint` and `toucan format`.

### Language packs for 1.1 (FG-19)

Requested 2026-12-14. Proofing data per language, run by the [analyzer](#analyzer-for-11-fg-18). Spec: [requirements](../specs/language-packs/requirements.md), [design](../specs/language-packs/design.md), [tasks](../specs/language-packs/tasks.md).

- [ ] Data-only pack format, and the `en` and `id` packs inside Toucan: punctuation, common mistakes, tested samples.
- [ ] Install from a file, go back to the previous version, and pin versions per project for teams and CI.
- [ ] Spelling dictionaries from packs after a licence check, and spelling in the CLI. Imported dictionaries keep working.
- [ ] Signed catalog, with updates between releases: off, notify (default) or automatic. **(you)** Packs repository and signing key.
- [ ] Check machine translation, AI and translation memory results before they are applied.

### Git integration (FG-06)

- [ ] Detect Git repositories and show per-key changes since the last commit.
- [ ] Add a Source Control panel with staged/unstaged files and per-key diffs (APP-01).
- [ ] Add optional auto-commit on save with a configurable message template.

### Updates and platform integration

- [ ] Code signing for Windows and macOS (Developer ID and notarization; Authenticode or a signing service) once stable users and paid support or sponsorship cover it. See [REL-02](../known-bugs.md#rel-02) and [release signing](../release-signing.md). Was V1-41.
- [ ] Delta updates, background downloads and AppImage or Flatpak self-update. Verified download and install for the shipped packages moved into rc.2 (RC2-21).
- [ ] Add Linux AppImage/Flatpak distribution and complete XDG integration.
- [ ] Add macOS system-accent integration; the native menu bar and native shortcut ownership already exist.

### Editor, glossary, and reporting

- [ ] Add Markdown preview for translation values.
- [ ] Add a syntax-highlighted value editor, using the parser from [FG-18](#analyzer-for-11-fg-18) ([plan](../specs/design/editor-syntax-highlighting.md)).
- [ ] Raise the supported scale to 100,000 translations: editor cards only for the shown page, incremental validation of edits (comes with [FG-18](#analyzer-for-11-fg-18)), and a desktop save that does not run out of memory (QA-02, [performance](../performance.md)).
- [ ] Save YAML through document saving: a line-level editor that keeps comments, and a key root for Rails locale files (`en:`), with migration from full-rewrite projects.
- [ ] Add glossary TBX import/export.
- [ ] Export translation-progress reports as HTML/PDF and missing/unused-key reports per language.
- [ ] Export changes since a selected date and add a statistics dashboard with trends.
- [ ] Track exports as delivery: remember which export last included each translation's current value and show it beside the delivery state.

### Custom webhook translation engine (FG-14)

- [ ] Add configurable request-body templates and response-path mapping.
- [ ] Add timeout settings and safe retries for translation requests.
- [ ] Add opt-in on-save webhook notifications with explicit destination and payload configuration.

### Plugin system

Core plugins shipped in v0.18.0. See the [plugin guide](../plugins.md) and [original plan](../archive/plugin-system-plan.md).

- [ ] Add per-project validation rules, as entries in `.toucan/analysis.json` (part of [FG-18](#analyzer-for-11-fg-18)). The `.toucan/rules/` idea is dropped.
- [ ] Make signing mandatory for all plugins and add a plugin feed alongside the collaboration/auth milestone.

### Real-time collaboration

- [ ] Build Toucan Hub for authenticated presence and locking.
- [ ] Add WebSocket edit synchronization and concurrent-session conflict handling using the source-sync foundations.

### Advanced AI

- [ ] Add embedding-based translation-memory similarity.
- [ ] Add brand voice/tone profiles and translation-quality scoring.
- [ ] Extend deterministic glossary validation with optional domain-aware AI checks.

### CI/CD integrations

- [ ] Publish a GitHub Action for `toucan check`.
- [ ] Publish a GitLab CI template.
- [ ] Add configurable missing-translation thresholds for build failures.
