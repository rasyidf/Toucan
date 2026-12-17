---
title: "analyzer: tasks"
status: planned
progress: "0/10 phases; 6/6 phase 0 decisions"
updated: 2026-12-14
summary: "Work order for the analyzer in 1.1: decisions, engine, parser and dialects, fixes, configuration, plugin analyzers, language profiles, file style, hosts, then docs."
---
# Tasks: analyzer

Requirements: [requirements.md](requirements.md). Design: [design.md](design.md). Order across specs: [Toucan 1.1 overview](../toucan-1.1.md#work-order).

Starts after 1.0.0 is tagged, except the rc.2 fix below. Each phase leaves the build, tests, `dotnet format` and `ruff` clean, and can ship on its own.

## Fix in 1.0.0-rc.2 (RC2-24, APP-10)
- [x] Show one placeholder finding on the card: remove the second line and its check, and keep the *Show placeholder warnings* switch working. Move the `MissingPlaceholders` assertions in `PlaceholderEditingTests` to `InlineIssues`.

## Phase 0: decisions
- [x] 1.1 as the target, and the duplicate warning fixed in rc.2.
- [x] `.toucan/analysis.json` as the config file (2026-12-14).
- [x] New findings start as Warnings in existing projects (2026-12-14).
- [x] No rule code loads from the project folder; `.toucan/rules/` is dropped.
- [x] The first languages: en and id.
- [x] The next plugin API is 1.1 (2026-12-14).

## Phase 1: engine
- [ ] Tests that record today's result for every row in both requirements tables, marked with the intended result. Each correct translation gets a similar wrong one (R20).
- [ ] `AnalysisInput`, `Finding`, `IAnalyzerRule`, and the adapter for `IValidationRule` (R2, R18).
- [ ] Engine: policy, replaced findings, failure isolation, cancellation (R1, R3, R4).
- [ ] Move the eight rules. Duplicate source keys no longer throw.
- [ ] Switch every `IValidationPipeline` caller: card, Issues, CLI, both save paths, approval and plugin edits.

## Phase 2: parser and dialects
- [ ] `MessageParser` with ranges and recovery; property test that ranges rebuild any input (R6).
- [ ] Dialects, selection per file and detection, with fixtures per framework (R5).
- [ ] Token pairing and codes for `placeholder-mismatch` (R1, R7).
- [ ] `markup-mismatch` and `line-breaks` (R7).
- [ ] Correct translations that need no language data: printf order, colon names, repeated placeholders, gender choices, empty text, full-width punctuation, forbidden terms (R20).
- [ ] Move the placeholder marks on the card, placeholder rename, provider protection and spelling to the parser, one at a time with recorded behavior first.

## Phase 3: fixes
- [ ] `Fix`, `FixEngine`, verification, and refusal of stale text (R12, R13).
- [ ] Fixes for delimiters, near-miss names, whitespace and spelling suggestions.
- [ ] Card action and Issues *Fix* (R14).
- [ ] *Fix & Verify* dialog: apply and next, skip, apply all safe with its list, final check and summary (R14).
- [ ] Tests: one undo step, audit mode, generated files, approval withdrawal, overlapping fixes, a fix that fails its check, and a queue that changes after an edit.

## Phase 4: configuration
- [ ] `analysis.json` reader, writer, schema and layers (R15). Creating it keeps the settings in effect; after that, personal defaults do not apply.
- [ ] Presets, overrides, custom rules, and errors for invalid configuration.
- [ ] Suppressions with reasons, and unused-suppression findings (R16).
- [ ] Migration tests: projects from 0.23 to 1.0 keep their rule settings, and opening writes nothing.

## Phase 5: custom analyzers in plugins (R19)
The contract is written in phase 1 and used by the built-in rules first. This phase opens it to plugins. It needs phase 1 of the [language packs](../language-packs/tasks.md), because `LanguageProfile` becomes part of the frozen API.
- [ ] Plugin API 1.1: `PluginApi.Current`, package versions, and the `minHostVersion` rule for 1.1 to 1.3 with its message. Test a preview 1.1 plugin (refused), a 1.0 plugin and a new 1.1 plugin (both load).
- [ ] Add the `minHostVersion` rule to the compatibility policy, the plugin guide and the sample manifests.
- [ ] `AddAnalyzer` for both kinds in `IPluginContext`, `PluginContext` and `PluginHost`, with the plugin ID kept; reserved IDs, `plugins list` and module counts.
- [ ] `ConfigFieldType.TextList`, and analyzer options in `analysis.json` with migrations.
- [ ] Time limit, switching off a stuck analyzer, limits on edits, and the notice for an analyzer that is not available.
- [ ] Background analyzers on request, with spelling as the first one.
- [ ] `Toucan.Plugins.Testing`: run an analyzer and its fixes on sample texts.
- [ ] Sample plugin: `TodoMarkerRule` becomes an analyzer with a `markers` list option and ranges; a second analyzer shows a safe fix. Keep one old-style rule in the tests.
- [ ] Plugin guide section *Analyzers*, the package README, and the `docs/api/` baselines.
- [ ] Test with the built sample: desktop and CLI show the same findings, *Fix & Verify* applies its fix, and settings survive the plugin being turned off.

## Phase 6: language profiles
The CLDR data, profiles, typography data and first languages are phases 1 to 3 of the [language packs tasks](../language-packs/tasks.md). Only the rule that needs no pack is here.
- [ ] `plural-categories` from CLDR data, including suffix keys and forms without a number (R8).
- [ ] Simplified and added plurals, forms a language does not have, and regional languages with a fallback (R20).

## Phase 7: file style
- [ ] `FileStyleResolver`, with tests that today's effective options do not change (R17).
- [ ] `IFileFormatter` for JSON, i18next, ARB and `.properties`; same-content and idempotence tests on the format fixtures.
- [ ] Both save paths use the resolver; remove the second write in `SaveProject`.

## Phase 8: hosts
- [ ] `toucan lint` and `toucan format`; `toucan check` on the same engine (R18).
- [ ] Settings from option schemas, and the Analysis page in Project Properties.
- [ ] Keyboard, screen-reader and RTL checks for ranges and fixes.

## Phase 9: scale and docs
- [ ] Incremental analysis, equal to a full run after random edits; record the timings.
- [ ] Add tags, line breaks and the new placeholder syntax to the user guide and translator guide.
- [ ] Update the plugin guide, compatibility policy, terminology and validation reference, and CHANGELOG.
