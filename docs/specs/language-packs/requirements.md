---
title: "language-packs: requirements"
status: planned
progress: "0/16 requirements met"
updated: 2026-12-14
summary: "Proofing data per language (spelling, punctuation, common mistakes) as data-only packs that the analyzer runs, with signed updates and versions a team can pin. Planned for 1.1, starting with en and id."
---
# Requirements: language packs

Design: [design.md](design.md). Work order: [tasks.md](tasks.md). The engine that runs the packs is in the [analyzer spec](../analyzer/requirements.md). Shared rules and the order of work: [Toucan 1.1 overview](../toucan-1.1.md).

## Context

A **language pack** holds what Toucan needs to proofread one language, much like the proofing tools in Microsoft Office. It contains data and no code. The [analyzer](../analyzer/design.md) reads it, reports findings and offers fixes.

Machine translation is a different job and already separate. A provider writes a translation; a pack checks text, whoever wrote it.

### What exists today

| Piece | Today |
|---|---|
| Spelling | `SpellingService` with Hunspell dictionaries the user imports into `DictionaryRegistry`. No dictionary ships with Toucan. Not available in the CLI |
| Plurals | `PluralService` generates the same forms for every language |
| Direction, word matching | Separate code in `RtlHelper` and `GlossaryService` |
| Punctuation, quotes, common mistakes | Nothing |
| Machine translation | Providers in `Toucan.Modules.Providers`. `PretranslationService` protects placeholders and restores them. Results get no language check of their own |
| App updates | A daily check of GitHub releases. Downloads are checked against a signed checksum list and installed when Toucan quits (RC2-21) |

The update code only handles app packages: the URL, the file names and the rule "newer than the running Toucan" are fixed in `UpdateDownload`. Plugins have no feed and are not updated.

### Why not plugins

A plugin runs code and needs trust. A pack is data, so a fluent speaker can write one without C#, and installing one runs nobody's program. Checks that need code, such as splitting Japanese into words or grammar, stay [plugin analyzers](../analyzer/design.md#plugins).

## Goals

| | Goal |
|---|---|
| Specific | A translator working in Indonesian gets spelling, punctuation and common-mistake findings with fixes, offline. The data behind them can improve without waiting for a Toucan release. |
| Measurable | Every check in a pack has correct and incorrect samples that run in CI. On the review set of real translations, at least 95% of the findings from checks that are on by default are right. A tampered catalog or pack is refused in every test. |
| Achievable | Reuses the analyzer, the Hunspell engine, the signature check and the daily update check. |
| Relevant | Language knowledge moves out of the code, so adding a language needs a speaker and not a developer. |
| Time-bound | Toucan 1.1, with the analyzer. If 1.1 runs late, the catalog and updates can follow in a later 1.x without changing the pack format. |

## Decisions

Items with a date are confirmed. The others are recommendations, and **(you)** marks what needs the maintainer.

| Topic | Decision |
|---|---|
| One pack per language | Packs are separate from machine translation and from the analyzer engine. Requested 2026-12-14. |
| First languages | English (`en`) and Indonesian (`id`). Confirmed 2026-12-14. Both ship inside Toucan. |
| Updates | Packs can update on their own, between Toucan releases. Requested 2026-12-14. |
| Default for updates | *Notify*, with *Update automatically* as a choice, the same as app updates in rc.2. Packs are data and need no restart, so automatic could be the default later. Confirmed 2026-12-14. |
| Content | Data only. No scripts, no assemblies, no regular expressions that can run away. |
| Plurals and direction | Stay built in for every language, from CLDR. Basic checks must not depend on an installed pack. |
| Teams and CI | A project can pin pack versions in `.toucan/analysis.json`. Without pins, an updated pack could change a CI result with no change in the project. |
| Severity | A pack can set Info or Warning, never Error. Only a project can raise it. A pack update then cannot block approvals or pushes in a project that did not ask for that. |
| Where packs are published | Sources live in this repository. Releases go to a separate repository, because the update check reads only the newest 30 releases here, and pack releases would push app releases out. **(you)** Create it. |
| Signing | A key of its own, not the app update key. If one leaks, the other still holds. **(you)** Create it. |
| Dictionaries | `en` and `id` first ship without a dictionary and use one the user imported. A dictionary joins a pack after its licence is checked for that exact version, as the [engine decision](../resource-compatibility/m7-engine.md) requires. That decision ruled out bundling and downloading dictionaries for 1.0; this one allows it later, per dictionary. |
| Name in the app | *Language packs*. Confirmed 2026-12-14. The page says in one line that packs check translations and do not change the language of Toucan's menus, which is a separate setting. |

## Requirements

### Packs

1. **One documented format.** A pack is one file with a manifest, punctuation data, common mistakes, shared words and word endings, samples, licences and, optionally, a spelling dictionary. It has a JSON schema and a format version.
2. **Data only and bounded.** Loading a pack runs nothing from it. File count, sizes, entry counts and matching time have limits. A pack that breaks one is refused with the reason.
3. **Regions in one pack.** `en` covers `en-US` and `en-GB` with the differences between them. A region that has no data uses the base language.
4. **Sourced and tested.** Each check names its source and has at least one incorrect and one correct sample. `toucan lang test` runs them. A published pack passes all of them.

### With the analyzer

5. **Same findings as any other rule.** Pack findings have a position, message, severity, fixes, suppression and *Fix & Verify*, and appear on the card, in Issues and in the CLI.
6. **Prose only.** A pack check never reads or changes placeholders, tags or ICU structure.
7. **Each check can be turned off.** A project can turn off one entry of a pack, a whole rule, or the pack for a language.
8. **No pack, no guessing.** A language without a pack gets the neutral checks and CLDR data, never another language's rules. Toucan says when a pack is available.

### Spelling

9. **Existing dictionaries keep working.** Imported dictionaries, project assignments, fallbacks and word lists behave as today. A dictionary in a pack is used only when none of them applies.

### Installing and updating

10. **Works offline.** `en` and `id` work right after installing Toucan. Other packs can be installed from a file.
11. **Signed catalog.** Packs offered by Toucan come from a catalog signed with Toucan's pack key. A wrong signature, hash or size, or a catalog older than the last one accepted, is refused and nothing changes.
12. **Update choices.** Off, Notify or Update automatically, for all packs. Someone who turned off the check for app updates before packs existed starts with Off. Updates apply without a restart, never change a translation, and show what changed.
13. **Way back.** The previous version stays on disk and can be chosen again. A version withdrawn from the catalog is named, with what to use instead.
14. **Private.** The check downloads the same catalog for everyone. It does not send languages, text or project details. Downloading a pack does reveal to the host which pack was requested.

### Teams, CI and machine translation

15. **Repeatable results.** A project can pin a pack's version and hash. Machines with the same project files, pins and Toucan version get the same findings. Spelling in the desktop can differ, because people have their own words and dictionaries. The CLI downloads only when told to, and reports which packs a run used.
16. **Machine translation is checked.** Text from a provider or AI goes through the analyzer and the pack before it is applied, whichever provider wrote it. Providers know nothing about packs.

## Not in scope

- Grammar checking, thesaurus and hyphenation.
- Packs that contain code, and packs inside plugins.
- Translations of Toucan's own interface.
- Other people's catalogs. A pack from elsewhere is installed from a file and is not updated automatically.
- Sending packs to machine translation providers as instructions.
