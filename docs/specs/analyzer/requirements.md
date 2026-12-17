---
title: "analyzer: requirements"
status: planned
progress: "0/20 requirements met"
updated: 2026-12-14
summary: "One analyzer for placeholders, message syntax, language conventions and file style: one finding per mistake, real fixes, data-driven language rules, config independent of the project loader."
---
# Requirements: analyzer

Design: [design.md](design.md). Work order: [tasks.md](tasks.md). Language data, its updates and the first languages: [language packs](../language-packs/requirements.md). Shared rules and the order of work: [Toucan 1.1 overview](../toucan-1.1.md).

## Context

Toucan checks translations with eight rules run by `ValidationPipeline`. This spec replaces how those rules understand text, languages and configuration. It comes from a review of the docs and code on 2026-12-14.

In this spec, a **finding** is one reported problem, a **dialect** is the placeholder and message syntax a project uses (i18next, ICU, printf), and a **language profile** is the data about one language (plural categories, punctuation, direction).

### One mistake, several messages

Source `{{count}} items`, target `{count} éléments`. Before rc.2 the card showed two lines for this one mistake:

| Shown | Produced by |
|---|---|
| `Missing: {{count}} · Unexpected: {count}` | `PlaceholderMismatchRule`, through `InlineIssues` |
| `Missing: {{count}}` | `TranslationItemViewModel.MissingPlaceholders`, a second check that knows only `{{ }}` |

`TranslationCard.axaml` now renders only the first line. It still does not explain the brace mismatch or offer a fix.

An empty target has a similar overlap. `missing-translation` and `empty-value` both report it in the Issues panel and the CLI; only the inline view removes one, with a special case in `MainWindowViewModel`.

### Results of running today's rules

"Run" means the current rule code was executed on the sample in a scratch project. "Code" means it was read, not run.

| Sample or area | Today | Checked |
|---|---|---|
| `{{count}}` → `{{cuont}}` | Missing and unexpected, no link between them, no fix | Run |
| `{{count}}` → `{{ count }}` | Reported missing, although i18next accepts the spaces | Run |
| `{{0}}` or `${0}` dropped | Counted twice: `{{0}}, {0}` | Run |
| `{{price, number}}`, `{price, number}`, `%.2f`, `%ld`, `%(name)s`, `$t(key)` dropped | No finding | Run |
| `%{name}` dropped (Rails) | Reported as `{name}`, the wrong token | Run |
| `Note:please save`, translated | Error: `:please` is missing. It is prose, not a placeholder | Run |
| `<b>Save</b>` → `<b>Enregistrer`, or a lost line break | No finding | Run |
| Polish ICU plural with only `other` | No finding; plural categories are not checked per language | Run |
| `OK` → `OK`, or `Color` in `en-GB` | Reported as untranslated | Run |
| Same key twice in the source language | `placeholder-mismatch` throws, so `duplicate-key`, which runs later, never reports it | Run, at rule level |
| A plugin rule that throws | Stops the whole validation run | Code |

Until 2026-12-14 the user guide said that line breaks and broken tags are checked, and the translator guide listed `%.2f` and tags as protected. Neither is true in 1.0, so both guides were corrected.

### Correct translations that are reported

These translations are correct, and today's rules report them. All were run on 2026-12-14 on samples written for this purpose, so they show what can go wrong, not how often. The last column is the [intended result](design.md#correct-translations).

| Correct translation | Today | Intended |
|---|---|---|
| `Users` → `Nutzer:innen` (German), `EU:ssa` (Finnish) | Error: unexpected `:innen`, `:ssa` | None |
| `%s of %s` → `%2$s … %1$s` | Error: all missing and unexpected | None |
| `{{count}} item` → `Un élément` in the `_one` key | Error: missing `{{count}}` | None |
| ICU plural with `one` and `other` → Indonesian `{count} item` | Two Errors | None |
| `Selected: {count}` → Polish ICU plural on `count` | Two Errors | None |
| ICU select `male`, `female`, `other` → Indonesian with only `other` | Two Errors | None |
| The same select → Indonesian with no select | Four Errors | One Info |
| `{{name}}` twice in the source, once in the target | Error | Info |
| `item_one` and `item_other` → Indonesian with only `item_other` | Warning: missing | None |
| `en-GB` holds only what differs from `en` | Warning for every other key | None, if the framework falls back to `en` |
| Glossary `akun`, text `akunmu`; also Polish, German, Korean, Thai | Warning: use `akun` | None with language data, else Info |
| Forbidden English `die`, German text `die Datei` | Warning | Info |
| `Menu`, `Email`, `OK` the same in Indonesian | Info: identical | None with a language pack |
| `Name: ` → `名称：` | Info: whitespace differs | None |
| Empty in both languages, or one space in both | Two Warnings; the space is also reported as identical | One Info for empty, none for the space |

Toucan's own Indonesian texts, 1,005 entries, gave five findings: `Audit`, `Editor`, `Folder`, `Framework` and `OK`, all reported as untranslated. All five look correct.

### Where the knowledge is hardcoded

- **Placeholder syntax is defined in four places** that disagree: `PlaceholderService`, `TranslationPostProcessor` (protects text sent to providers), `SpellingText` and `MessageSyntaxService`. Every pattern applies to every project, whatever its framework. For example, `%.2f` becomes `⟨0⟩.2f` when protected.
- **Language knowledge is in code**: nine RTL codes in `RtlHelper`, only `one` and `other` generated by `PluralService` for every language, three genders in `GenderService`, and a CJK character range in `GlossaryService`. No rule knows any language's punctuation or quotes.
- **Rule configuration is on/off and severity only.** `CustomValidationRule` supports maximum length, forbidden words, regex and required, but nothing creates it. Its maximum-length fix cuts the text, possibly inside a placeholder.
- **No built-in rule produces a fix.** Only AI findings do. `SuggestedFix` is a whole replacement string with no position. Project spelling results put suggestions in the message, so they cannot be applied from the Issues panel.

### Where analysis and formatting are tied to the project

- Glossary and policy need `ProjectValidationContext`, which carries all of `ProjectSettings`. The rule contract has no framework or format, so a rule cannot tell which dialect applies.
- File style has overlapping settings: `ResourceOptions` (project and per file) and the older `TextEncoding`, `LineEnding` and `InputEncoding`. `TranslationOrder` overlaps with `ResourceOptions.Order`.
- `ProjectService.EffectiveOptions` merges them. Each format writer applies them. `ProjectService.SaveProject` then rewrites some files again through `ProjectTextFormat`, and document projects take another path in `WorkspaceDocumentSavePlanner`.
- File style can only be applied by saving. There is no way to check it or to format without another edit.

### What plugins can do today

Plugins can add an `IValidationRule` through `AddValidationRule`. It appears in Settings with a switch and a severity. It cannot do what this spec needs:

| Needed by an analyzer | Plugin API 1.0 |
|---|---|
| Position of the problem in the text | No. `ValidationResult` has a key and language only |
| A fix as a text edit, or several choices | No. One whole replacement string |
| Options per rule, per project | No. `SetConfiguration` is per plugin and is stored outside the project's shared files |
| A list option, such as allowed words | No. `ConfigFieldType` has no list |
| Framework, dialect, parsed message, language data | No. Only all items and the source language |
| Checking one edited key | No. A rule gets the whole project or whatever items the host passes |
| Slow or online checks | No. `Validate` is synchronous and runs on save |
| Naming the plugin when a rule fails | No. The host registers the rule without its plugin ID |
| Tests for findings and fixes | No. The test host records rules but does not run them |

## Goals

| | Goal |
|---|---|
| Specific | Every surface (card, Issues panel, CLI, save, approval, plugins) shows the same findings from one engine. A finding says what is wrong, where, and how to fix it when the fix is known. |
| Measurable | Each row of the two results tables above becomes a test with the corrected outcome. One mistake gives one finding. A full run on 20,000 translations takes under 1 s, and one edited key under 20 ms, on the [reference machine](../../performance.md). |
| Achievable | Reuses the ICU parser, rule IDs, policy merge, framework profiles, `ResourceOptions`, Hunspell and grouped undo. |
| Relevant | Wrong or duplicate findings teach translators to ignore the panel, and with *Require valid translations to approve*, Error findings block approval and push. |
| Time-bound | Toucan 1.1, after 1.0.0. The duplicate line on the card is fixed earlier, in 1.0.0-rc.2. |

## Decisions

Items with a date are confirmed. The others are recommendations.

| Topic | Decision |
|---|---|
| Release | 1.1, because of the 1.0 feature freeze. The second card check is removed earlier, in rc.2 (APP-10). Updated 2026-12-15. |
| Config location | `.toucan/analysis.json`, committed with the project and usable without `toucan.tproj`. Existing `validationRules` in the manifest keep working as a lower layer. Confirmed 2026-12-14. |
| The planned `.toucan/rules/` | It was a one-line backlog item from the first plugin plan, never designed. The roadmap called it rule *files*, and the plugin guide called it rule *plugins*. Rule files (maximum length, forbidden words, patterns) become entries in `analysis.json`. Rules written in code stay in installed plugins: loading code from a project folder would let a cloned repository bring its own code. Dropped 2026-12-14. |
| New findings in strict projects | New rules start at Warning or Info. A newly recognized token in `placeholder-mismatch` is also a Warning until the project accepts the new baseline, so an update does not start blocking approvals or pushes. Confirmed 2026-12-14. |
| Language data | Plural categories and direction come from Unicode CLDR, are generated into a data file and are built in for every language. Punctuation, common mistakes and dictionaries come from [language packs](../language-packs/requirements.md), which contain data only and can update between releases. The first packs are English (`en`) and Indonesian (`id`), confirmed 2026-12-14, and ship inside Toucan. Every other language gets its CLDR data and the neutral checks until it has a pack. |
| Personal defaults | A project with `analysis.json` does not use personal rule defaults, so every machine and CI get the same rules. When Toucan creates the file, it writes the settings in effect, so nothing changes for that user. |
| Automatic changes | Nothing is fixed on save or while typing. Fixes run only when asked. |
| Fixing many | A *Fix & Verify* button goes through the fixes: apply one and go to the next, or apply all. Requested 2026-12-14. *Apply all* covers safe fixes only; the rest are applied one at a time. |
| Custom analyzers | Plugins can add analyzers with the same contract the built-in rules use. Requested 2026-12-14. They are part of 1.1, not a later step. |
| Plugin API number | The analyzer contract ships as plugin API **1.1**, as the [compatibility policy](../../compatibility.md#plugin-api) says. Confirmed 2026-12-14. The previews also used 1.1 to 1.3, so a plugin that declares one of these must also set `minHostVersion` to 1.1.0 or later. Without it, Toucan treats the plugin as a preview build and refuses it (see [design](design.md#version-number)). |
| Correct translations | A placeholder used fewer times is Info. Simplifying a plural or gender choice is accepted when the language allows it. Word endings and words shared between languages come from language packs. Confirmed 2026-12-14. |
| Rule IDs | The eight existing IDs stay, so saved settings keep working. |

## Requirements

### Findings

1. **One finding per mistake.** A missing and an unexpected token that belong together are one finding. When two rules describe the same cause at the same place, the more specific one is shown. The card has no check of its own.
2. **Precise and explained.** A finding has a rule ID, a code for the exact case, a severity, a key, a language, a text range when there is one, and a message naming the problem: "`{count}` should be `{{count}}`".
3. **Same result everywhere.** Card, Issues panel, CLI, save, approval, push, plugin edits and [machine translation results](../language-packs/design.md#machine-translation) use the same engine and policy. No surface filters by rule ID.
4. **One failing rule does not stop the rest.** A rule that throws or times out is reported once by name, and the other rules finish. A strict approval or push waits for a complete run and says why ([when findings block something](../toucan-1.1.md#when-findings-block-something)).

### Message syntax

5. **The dialect comes from the project.** It is chosen per file: explicit setting, then framework, then format, then detection from the source texts. The chosen dialect and the reason are visible. Text that is not syntax in that dialect is prose.
6. **One parser for everyone.** Validation, highlighting, spelling, placeholder rename and provider protection read the same parsed message. Parsing keeps every character, including in broken text.
7. **Structure is compared, not strings.** Names, types and formats are compared separately, so reordering and harmless spacing are not findings. Markup tags, line breaks and nested references such as `$t(key)` are covered.
8. **Plurals follow the language.** ICU branches and suffix keys (`_one`, `_few`) are checked against the target language's categories. A form that may omit the number, such as "one item", is not reported for a missing count.

### Languages

9. **Language behavior is data.** Plural categories, direction, punctuation, quotes and word boundaries come from language profiles. Lookup follows the tag: `fr-CA`, `fr`, then a neutral profile. Adding a language needs no code, only a [language pack](../language-packs/design.md#pack-format).
10. **Projects can adjust a language.** A project can override part of a profile, including plural categories. An unknown language gets only neutral checks, never English rules.
11. **Language checks are separate rules.** Punctuation, spacing, quotes, end punctuation, repeated words, common mistakes and spelling can each be switched on, off or configured. Plain typos stay with Hunspell and report through the same engine.

### Fixes

12. **A fix is a set of text edits** with a description and a safety level. *Safe* means it has one correct result and cannot change meaning, such as restoring a delimiter. *Review* means a person must look at it, such as a near-miss name or a spelling suggestion. With no reliable fix, none is offered.
13. **Fixes are verified.** Before a fix is offered or applied, the result is analyzed. A fix that leaves its finding or adds another of equal or higher severity is dropped. A fix for changed text is refused.
14. **Fix & Verify.** One finding can be fixed from the card or the Issues panel. *Fix & Verify* opens the fixable findings of a rule, language or project one by one, with the source, the current text and the fixed text. *Apply & next* applies the fix, checks the entry again, shows the result and moves on. *Skip* leaves the finding. *Apply all safe* applies every remaining safe fix after showing the list. At the end it checks the whole project and reports what was fixed, skipped and left. Verifying never approves a translation. Each action is one undo step, respects audit mode and edit permissions, and withdraws approval as a manual edit does.

### Configuration

15. **Rules have typed options.** A rule declares its options, and Settings and the CLI read that declaration. Configuration can target languages, key patterns and files, start from a preset, and define the four custom rule types. An unknown rule or invalid value is reported, never ignored.
16. **Deliberate exceptions are kept.** A finding can be suppressed for a key and language with a reason. A suppression that no longer matches anything is reported. *Dismiss* stays temporary.

### Formatting and hosts

17. **File style is its own component.** Encoding, line endings, indentation, key order, escapes and final newline come from one resolved style, independent of loading and saving. It can be checked or applied without changing a translation. Every format says which options it supports. Saving still preserves existing style by default.
18. **Usable without the desktop or a manifest.** `toucan lint` and `toucan format` work on a plain resource folder, with `--check` or `--fix` as applicable, and JSON and SARIF output for lint. Options and exit codes follow the [common rules](../toucan-1.1.md#command-line). `toucan check` keeps its arguments and exit codes. Existing plugin rules run unchanged.

### Plugins

19. **Plugins can add custom analyzers.** A plugin analyzer has the same input, options, positions, fixes, suppression and *Fix & Verify* as a built-in one, and appears in the same places, with the plugin's name.
    - It works in the desktop and the CLI, and needs no UI assembly.
    - It loads only from an installed and trusted plugin. A project can configure it but cannot install or load it.
    - A project that configures an analyzer that is not available keeps its settings and says which one is missing.
    - Slow or online analyzers run only when asked, never on typing, save or approval.
    - The plugin guide, the sample plugin and the test package cover writing and testing one.

### Correct translations

20. **Correct translations stay quiet.** A translation is not reported because its language needs fewer forms, other word endings, another order or other spacing than the source. When Toucan cannot tell, the finding is Info. Each row of the [table](#correct-translations-that-are-reported) has a test, next to a similar wrong translation that is still reported.

## Not in scope

- Grammar or style judgement. That stays with the AI review, which remains optional.
- Rewriting source code or renaming keys (see [structure tools](../structure-tools/requirements.md)).
- ICU MessageFormat 2, and executing messages to check their output.
- The highlighting UI. This spec supplies the parser that the [highlighting plan](../design/editor-syntax-highlighting.md) needs.
- Downloading by the analyzer. It reads what is installed; [language packs](../language-packs/design.md#catalog-and-updates) describe how that data is updated. Rules in code are never downloaded.
