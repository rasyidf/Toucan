---
title: "language-packs: tasks"
status: planned
progress: "0/9 phases; 5/7 phase 0 decisions"
updated: 2026-12-14
summary: "Work order for language packs in 1.1: decisions, format, rules, the en and id packs, store and pins, spelling, catalog and updates, machine translation checks, then docs."
---
# Tasks: language packs

Requirements: [requirements.md](requirements.md). Design: [design.md](design.md).

Needs phases 1 to 4 of the [analyzer](../analyzer/tasks.md): engine, parser, fixes and configuration. Phase 4 here also needs `toucan lint` and the Analysis page (analyzer phase 8), and phase 5 needs background analyzers (analyzer phase 5). Order across specs: [Toucan 1.1 overview](../toucan-1.1.md#work-order). Each phase leaves the build, tests, `dotnet format` and `ruff` clean, and can ship on its own.

## Phase 0: decisions
- [x] One data pack per language, apart from machine translation (2026-12-14).
- [x] `en` and `id` first (2026-12-14).
- [x] Packs update on their own (2026-12-14).
- [x] *Notify* as the default for updates (2026-12-14).
- [x] *Language packs* as the name in the app (2026-12-14).
- [ ] **(you)** Create the packs repository and the pack signing key. Record who holds the key in [release signing](../../release-signing.md).
- [ ] **(you)** Who reviews `en` and `id`, and the licence for the data Toucan writes itself.

## Phase 1: format
- [ ] CLDR generator in `tools/`, committed data, licence notice (analyzer R9).
- [ ] `LanguageProfile`, layers and lookup, with project overrides (analyzer R9, R10).
- [ ] Pack reader with limits, and the JSON schema (R1, R2, R3).
- [ ] Use profiles for direction, plural forms and glossary word matching.

## Phase 2: rules
- [ ] `common-mistakes`: whole words, case, exceptions, patterns, regions (R5, R6).
- [ ] `punctuation-spacing`, `quotes`, `end-punctuation` and `repeated-words` read the profile.
- [ ] Turn off one entry; order between `common-mistakes`, `local-spelling` and `glossary` (R7).
- [ ] Shared words in `untranslated-copy`; endings and compounds in `glossary` (analyzer R20).
- [ ] Severity limit for packs, and `safe` only for packs from Toucan.

## Phase 3: the `en` and `id` packs
- [ ] `toucan lang test`, and reproducible pack builds in CI (R4).
- [ ] Punctuation data, common mistakes, shared words and endings for both, each with a source and samples.
- [ ] Review set, and the result per entry. Entries below 95% are off.
- [ ] Embed both in `Toucan.Core.Common` (R10).

## Phase 4: store and pins
- [ ] Store with atomic install, lock, hash check, previous version and cleanup (R13).
- [ ] Install from a file, in the desktop and CLI (R10).
- [ ] Pins in `analysis.json`, missing pins as an incomplete run, packs named in `lint` output (R15).
- [ ] *Pin current versions* and *Update pins…* with the difference in findings.

## Phase 5: spelling
- [ ] Dictionary order, with tests that existing registries and projects get the same dictionary (R9).
- [ ] `local-spelling` in `toucan lint --background`, without personal words.
- [ ] Licence check of one `en` and one `id` dictionary. Add each to its pack only if it passes.

## Phase 6: catalog and updates
- [ ] Split the shared signed download out of `UpdateDownload`, with its host list. The caller passes the accepted keys: one for app updates, up to two for packs. App update tests stay unchanged.
- [ ] Catalog reader: keys, sequence, hosts, retry, newest usable version (R11).
- [ ] Release workflow for the packs repository, which refuses to publish unsigned or untested packs.
- [ ] First value of the update choice: Off when the app check is off, else Notify (R12).
- [ ] Update choices, notices, *What changed*, going back, withdrawn versions (R12, R13).
- [ ] `toucan lang update` and `restore`. The CLI makes no request otherwise (R15).
- [ ] Rehearse with a test catalog and key: update, tampered pack, old catalog, offline, withdrawn version, a retired key, and an app update with newer embedded packs.

## Phase 7: machine translation and pages
- [ ] Analyze suggestions in the Pre-translate preview, `toucan translate` and translation memory (R16).
- [ ] *Fix safe findings* in the preview, and *Apply translations* that leaves out rows with errors unless they are included.
- [ ] *Language packs* page, pack details on findings, and the offer for a language without a pack (R8).
- [ ] Keyboard and screen-reader checks, and Indonesian texts for the new UI.

## Phase 8: docs
- [ ] Guide for writing a pack, for people who do not write code.
- [ ] User guide and translator guide: proofing, updates, pins. CI example with `restore` and `lint`.
- [ ] Compatibility policy: pack format, catalog format, `state.json` and entry IDs.
- [ ] Privacy text for the catalog request, [known limitations](../../known-limitations.md), terminology and CHANGELOG.
