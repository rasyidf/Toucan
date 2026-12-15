---
title: "Toucan 1.1: how the specs fit together"
status: planned
progress: "0/6 steps"
updated: 2026-12-14
summary: "The map for 1.1: which spec owns which decision, shared words, files, CLI rules, when findings block something, and one work order across analyzer, language packs and structure tools."
---
# Toucan 1.1: how the specs fit together

Toucan 1.1 is planned in several specs. This page holds what they share. If a spec and this page disagree about something listed here, this page is right and the spec needs a fix. Details stay in the specs.

| Spec | Adds | Roadmap |
|---|---|---|
| [Analyzer](analyzer/requirements.md) | One engine for checks and fixes, configuration, plugin analyzers, file style | FG-18 |
| [Language packs](language-packs/requirements.md) | Language data for the analyzer, with updates and pins | FG-19 |
| [Structure tools](structure-tools/requirements.md) | Bulk changes to keys, namespaces and packages | FG-17 |

Related, with no release decided: [syntax highlighting](design/editor-syntax-highlighting.md) uses the analyzer's parser, and [multiple windows](multi-window/requirements.md) changes what is shared between projects. [Auto-update](auto-update/requirements.md) belongs to 1.0; language packs reuse its download check.

## Who decides what

| Topic | Owner |
|---|---|
| Placeholder and message syntax, for every feature that reads it | [Analyzer: messages and dialects](analyzer/design.md#messages-and-dialects) |
| Which findings exist, their severity, fixes and suppression | [Analyzer: rules](analyzer/design.md#rules) |
| Plural categories and text direction | Built in from CLDR, [analyzer: language profiles](analyzer/design.md#language-profiles) |
| Punctuation, common mistakes, word lists, dictionaries in packs | [Language packs](language-packs/design.md#pack-format) |
| Pack storage, pins, catalog and updates | [Language packs](language-packs/design.md#store-and-versions) |
| Checks on machine translation results | [Language packs: machine translation](language-packs/design.md#machine-translation) |
| Encoding, line endings, indentation and key order | [Analyzer: file style](analyzer/design.md#file-style) |
| Renaming, moving, merging and deleting keys | [Structure tools](structure-tools/design.md). Analyzer fixes never change keys |
| What is sent to a content source | [Content sources](content-sources/design.md) |
| Plugin API versions | [Compatibility policy](../compatibility.md#plugin-api) and [analyzer: version number](analyzer/design.md#version-number) |
| App updates | [Auto-update](auto-update/design.md) |
| How 1.0 validates today | [Terminology and validation](v0.25-terminology-validation.md) |

## Words

| Word | Means |
|---|---|
| Finding | One reported problem. Not "issue" or "warning", except in the name of the Issues panel |
| Rule, analyzer | A rule is what a user switches on or off. An analyzer is the code behind a rule; plugins add analyzers |
| Entry of a pack | One common mistake in a pack. It can be turned off alone, but is not a rule |
| Dialect | The placeholder and message syntax of a file, such as i18next or ICU |
| Language profile | What rules know about one language, after CLDR, pack and project data are combined |
| Language pack | Data to check one language. Never someone's translated files, and never the language of Toucan's menus |
| Package | A part of a project (`PackageService`). Unrelated to language packs |
| Dictionary | A Hunspell spelling dictionary. The *Dictionary* panel shows the project's glossary |

## Files

| File | Shared | Owner |
|---|---|---|
| `toucan.tproj` | Yes | Project: languages, glossary, spelling choices, older `validationRules` |
| `.toucan/analysis.json` | Yes | Analyzer: rules, dialect, overrides, suppressions, pack pins. Structure tools update the keys in it |
| `<user data>/Toucan/dictionaries/` | No | Imported dictionaries and personal words |
| `<user data>/Toucan/language-packs/` | No | Installed packs |
| `project-defaults.json` in user data | No | Personal defaults, used only for projects with no `analysis.json` |

The last point makes results repeatable: once a project has `analysis.json`, nobody's personal rule settings change its findings. Personal words still apply to spelling in the desktop, and never in the CLI.

## When findings block something

Saving a draft is never blocked. *Require valid translations to approve* in Project Properties turns the strict checks on, as in 1.0.

| Action | An Error finding | An incomplete run |
|---|---|---|
| Save | Nothing is blocked | Nothing is blocked |
| Approve, strict | That translation cannot be approved | Nothing can be approved until the check can run |
| Push, strict | The value is left out. For services that store whole files, the file waits | Nothing is pushed |
| Approve or push, not strict | Nothing is blocked | Nothing is blocked |
| Apply machine translation | The row is left out unless it is included by hand | The rows can be applied, with a notice |
| `toucan lint` | Exit 1 | Exit 2 |
| `toucan check` | Exit 1 | Exit 1 |

A run is incomplete when a rule failed or timed out, `analysis.json` cannot be read, a pinned pack is missing, or an analyzer that the project sets to Error is not available.

New rules and pack entries start at Info or Warning. A pack can never set Error.

## Updates

Three things can be updated, each in its own way:

| | Toucan | Language packs | Plugins |
|---|---|---|---|
| From | 1.0.0-rc.2 | 1.1 or a later 1.x | Not planned for 1.1 |
| Newer version found by | Daily check of the releases | Daily check of the signed catalog | The user |
| Default | Notify | Notify, or Off if the app check was off | None |
| Can be automatic | Yes, opt-in | Yes, opt-in | No |
| What proves it is genuine | Signed checksum list, app key | Signed catalog, pack key | Nothing. The user trusts the exact files |
| Takes effect | After quitting | At once, between analysis runs | After a restart and new trust |
| Way back | The old copy, until the new version has opened. None for the Windows installer | Previous version and pins | Put the old folder back and trust it |
| Spec | [Auto-update](auto-update/design.md) | [Language packs](language-packs/design.md#catalog-and-updates) | [Plugin guide](../plugins.md#updating-a-plugin) |

Toucan and packs share the download code and its host list, and nothing else. Packs and plugins are in the user's data folder, so an app update does not replace them. A plugin feed waits for plugin signing: a plugin is code, so fetching it without a signature would be worse than today.

## Command line

New commands follow the ones that exist:

- The folder is the first argument after the command and can be left out: `toucan lint [folder]`.
- `-l` or `--lang` names a language. `--format` stays the name of a file format.
- `--json` prints the result as JSON. `lint` also has `--sarif`.
- `--dry-run` shows changes and writes nothing.
- Exit codes: 0 done; 1 failed, or errors were found; 2 the command needs something before it can finish, such as a choice for a conflict or a missing pack.
- Nothing is downloaded unless the command says so: `toucan lang install`, `update` and `restore`.
- Saving uses the same path as `toucan set`.

| Commands | Spec |
|---|---|
| `lint`, `format` | Analyzer |
| `lang` | Language packs |
| `keys`, `namespaces`, `packages`, `project` | Structure tools |

## Plugin API

Toucan 1.1 ships plugin API **1.1**. It adds analyzers, the message parser and the language profile to read, and a list field for settings. Structure tools and language packs add nothing to it. Structure edits by plugins can come in a later minor version.

`LanguageProfile` becomes part of the frozen API, so it has to be finished before analyzers are opened to plugins. That decides part of the order below.

## Work order

| Step | Work | Needs |
|---|---|---|
| 1 | Analyzer phases 1 to 4: engine, parser, fixes, configuration | 1.0.0 tagged |
| 2 | Language packs phases 1 to 3: profiles, rules, `en` and `id`. Analyzer phase 6: plurals | Step 1 |
| 3 | Analyzer phase 5: plugin analyzers. Analyzer phase 8: `lint`, settings pages | Step 2 |
| 4 | Language packs phases 4, 5 and 7: store and pins, spelling, machine translation and pages | Step 3 |
| 5 | Language packs phase 6: catalog and updates | Step 4 |
| 6 | Docs and scale: analyzer phase 9, language packs phase 8 | Steps 1 to 5 |

Two parts can run beside this order:

- **Analyzer phase 7, file style**, needs nothing from the other phases except `toucan format` in phase 8.
- **Structure tools** need only analyzer phase 4, for the keys in `analysis.json`.

If 1.1 gets too large, step 5 moves to a later 1.x first, then file style. Neither changes a format or contract that has shipped by then.
