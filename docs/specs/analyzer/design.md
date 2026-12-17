---
title: "analyzer: design"
status: planned
updated: 2026-12-14
summary: "A pure analysis engine over parsed messages, dialects and language profiles; findings carry verified text edits; config and file style are resolved outside ProjectService."
---
# Design: analyzer

Requirements: [requirements.md](requirements.md). Work order: [tasks.md](tasks.md). Shared rules: [Toucan 1.1 overview](../toucan-1.1.md). Type names are proposals.

## Overview

```mermaid
flowchart LR
  H[Desktop, CLI,<br/>save, approval] --> C[Config resolver]
  H --> I[AnalysisInput]
  C --> I
  D[Dialects] --> P[Message parser]
  I --> P
  P --> R[Rules]
  K[Language packs] --> L[Language profiles]
  L --> R
  R --> M[Merge, suppress,<br/>severity]
  M --> F[Findings]
  F --> X[Fix engine]
  X --> W[Workspace edit,<br/>one undo step]
  S[Style resolver] --> T[File formatter]
```

The engine reads no files and knows no `ProjectSettings`. A host builds the input, and the engine returns findings. Only the workspace changes text.

| Part | Project | Why there |
|---|---|---|
| Contracts for rules, findings and edits | `Toucan.Plugins.Abstractions` | Plugins need them |
| Message parser and built-in dialects; language profile type | `Toucan.Plugins.Abstractions` | Plugins and `Toucan.Plugins.Testing` reference only this package, and must parse exactly as Toucan does. One public entry point; the rest is internal |
| CLDR data, [language pack](../language-packs/design.md) reader and profile lookup | `Toucan.Core.Common` | Modules and Core both use it; modules cannot reference Core |
| Built-in rules | `Toucan.Modules.Validation` | Already there. `GlossaryRule` moves in from Core, and its entry type moves to the contracts because `AnalysisContext` exposes it |
| `local-spelling` | `Toucan.Core` | It needs `SpellingService` and Hunspell, which modules cannot reference |
| Engine, config, fix engine | `Toucan.Core` | Shared by the desktop and CLI |

This keeps the boundaries in [ArchitectureTests](../../../tests/Toucan.Core.Tests/Modules/ArchitectureTests.cs).

## Input and findings

`AnalysisInput` holds the entries (key, language, value, file, format metadata), source language, glossary, dialect per file, language profiles, and resolved configuration. It is immutable, so a run can happen off the UI thread. Entries use the workspace entry ID where there is one, so two entries with the same display key are never merged.

| `Finding` field | Content |
|---|---|
| `RuleId`, `Code` | `placeholder-mismatch`, `wrong-delimiter` |
| `Severity` | After policy |
| `Key`, `Language`, `EntryId`, `File` | Where. `File` alone for style findings |
| `Range` | Start and length in UTF-16 units, as Avalonia and `SpellingIssue` use |
| `Message`, `Arguments` | English text plus the values, so the desktop can localize it |
| `Fixes` | Zero or more; the first is preferred |

### One finding per mistake

`placeholder-mismatch` pairs tokens instead of listing two sets. After equal tokens are removed, it tries these steps in order:

| Step | Code | Example | Fix |
|---|---|---|---|
| Same name, wrong delimiters | `wrong-delimiter` | `{count}` or `{{count}` for `{{count}}` | Safe |
| Same name, different type or format | `wrong-format` | `{{price}}` for `{{price, number}}` | Review |
| One unambiguous near miss | `misspelled-name` | `{{cuont}}` for `{{count}}` | Review |
| One of each left | `renamed` | `{{other}}` for `{{name}}` | Review |
| Left only in the source | `missing` | | None; *Insert at cursor* is an editor action |
| Left only in the target | `unexpected` | | None |

Tokens that differ only in how often they occur do not reach these steps. The name is there, so the finding is `different-count`, Info, with no fix.

The first step also looks at text the dialect treats as prose, because `{count}` is not a placeholder in i18next. It applies only when the source has that name and the target lacks it.

Across rules, a rule can declare that its finding replaces another's for the same entry, or for the same range when both have one. `missing-translation` replaces `empty-value`, and a syntax error replaces placeholder and plural findings for that message. This replaces the special case in `ValidateInlineItem`.

## Messages and dialects

`MessageParser.Parse(text, dialect)` returns a tree of `Text`, `Placeholder` (name, type, format), `Plural`, `Select`, `Tag`, `Reference` and `Invalid` nodes. Each has its range. Joining the ranges gives back the original text. The existing ICU parser becomes the ICU part of this parser and gains ranges and error recovery.

| Dialect | Syntax | Default for |
|---|---|---|
| `i18next` | `{{name}}`, `{{name, format}}`, `$t(key)`, plural suffix keys | `i18next` |
| `icu` | `{name}`, `{name, type, style}`, plural, select, quoting | `flutter-arb`, `formatjs` |
| `printf` | `%s`, `%1$s`, `%.2f`, `%ld`, `%@`, `%%` | `android`, `ios-strings`, `gettext` |
| `python` | `%(name)s`, `{name}` | Chosen explicitly or detected, for PO |
| `ruby` | `%{name}`, `%<name>d` | `rails-yaml` |
| `laravel` | `:name`, `:Name`, `:NAME`, `\|` plurals | Laravel PHP format |
| `dotnet` | `{0}`, `{0:N2}`, `{{` as a literal brace | `dotnet-resx` |
| `java` | `{0}`, `{0,number}`, quoting | `java-resourcebundle` |
| `generic` | Today's unambiguous tokens and numbered `%1`, without `:name` | Anything else |

- Markup is an option on top of a dialect, not a dialect.
- A dialect is a class when it needs a grammar, and configuration when it only needs delimiters. Projects with their own interpolation set `prefix` and `suffix` on `i18next`.
- Detection reads a sample of source values and picks a dialect only when the evidence is clear; otherwise it uses `generic`. It runs once per file, not per message.
- A content source can declare the syntax of its values (`SourceValueModel`). It is a hint for detection: `Icu` suggests `icu`, the other values suggest nothing. The file's own setting, framework and format come first.
- ARB `@key.placeholders` metadata supplies names and types when present.
- The `${name}` token stays in `generic`.

`PlaceholderService` becomes a thin adapter with the old result types. `TranslationPostProcessor` and `SpellingText` move to the parser. Each switch first records current behavior in tests, because they differ on purpose in places: spelling must read prose inside ICU branches, while provider protection must hide structure. The placeholder marks on the card (`PlaceholderHighlight`) move too.

## Language profiles

A language profile is what rules know about one language. Each field comes from the last layer that sets it:

1. Neutral base.
2. CLDR data for the language: plural categories and direction, built in for every language.
3. The [language pack](../language-packs/design.md#how-the-analyzer-uses-a-pack), if there is one: punctuation, quotes, spacing and word boundaries, with regional differences.
4. `languages` in the project's `analysis.json`.

```json
{
  "tag": "id",
  "direction": "ltr",
  "plurals": { "cardinal": ["other"], "ordinal": ["other"] },
  "punctuation": {
    "noSpaceBefore": [":", ";", "!", "?", ",", "."],
    "quotes": ["“", "”"]
  },
  "wordBoundaries": "spaces"
}
```

This shows a merged profile; the real values come from the generator and the pack. Lookup follows the parents in CLDR (`zh-TW` belongs to `zh-Hant`), then shorter tags (`fr-CA`, `fr`), then the neutral base. Scripts are never crossed. Packs use the same lookup.

English and Indonesian already differ where it matters: English has `one` and `other`, Indonesian only `other`, so an Indonesian message with no `one` form is complete. The format also has room for languages that need other things, such as the no-break space before `:` in French.

A script in `tools/` generates plurals and direction from a pinned CLDR release. The output is committed, so builds need no network. The CLDR license goes to `third-party/`. `RtlHelper`, `PluralService.GenerateMissingForms` and `GlossaryService` word matching read profiles. Gender forms are not a property of a language, so they become an option of the gender command.

The host resolves packs and passes the profiles in `AnalysisInput`. The engine does not know where they are stored or how they are updated.

A language needs the categories it uses for whole numbers below one million, and `other`. French `many`, for larger numbers, is therefore optional. A needed category that is missing from a suffix key or ICU message is a Warning, and a category the language never uses is Info. Exact selectors such as `=0` are always allowed.

## Rules

A rule is an `IAnalyzerRule`: a descriptor (ID, name, category, default severity, scope, option schema, replaced rules) and `Analyze(context, report)`. The option schema reuses the plugin `ConfigSchema`, so Settings can render it. Built-in rules and [plugin analyzers](#plugins) use this same contract. Built-in rules that need word lists or common mistakes also ask the context for `IPackContent`, an interface in `Toucan.Core.Common` that plugins cannot reference. Scope is `Entry` (one key in all languages), `Project` or `File`. It tells the engine what to run again after an edit.

| Category | Rules | Default |
|---|---|---|
| Completeness | `missing-translation`, `empty-value`, `untranslated-copy`, `duplicate-key` (existing) | As today, except for [correct translations](#correct-translations). `untranslated-copy` skips variants of one language, text with no letters, and an `allow` list |
| Syntax | `placeholder-mismatch`, `message-syntax` (existing) | Error for what today's rules recognize; Warning for what is new |
| Syntax | `plural-categories`, `markup-mismatch`, `line-breaks` (new) | Warning |
| Typography | `whitespace-mismatch` (existing), `punctuation-spacing`, `quotes`, `end-punctuation`, `repeated-words` (new) | Info; off for a language without data |
| Language | `common-mistakes` (new): entries from the [language pack](../language-packs/design.md#common-mistakes) | Info or Warning, set per entry; off for a language without a pack |
| Terminology | `glossary` (existing) | Warning or Info, see [correct translations](#correct-translations) |
| Spelling | `local-spelling` (existing results, now a rule) | Warning. On the card while typing, and for the project on request, as today. In the CLI with `--background` |
| Custom | `max-length`, `forbidden-words`, `pattern`, `required` | Only when configured. `max-length` has no automatic fix |
| File style | `file-style` (new) | Off in the desktop; used by `toucan format --check` |

Spelling is asynchronous and slow, so the engine has a background group that reports later with the input revision. A stale result is dropped, as `CheckProjectSpelling` does now.

### Correct translations

Each case names what makes a translation correct, and what is still reported (R20). Severities are defaults; a project can change them.

| Case | Not reported | Still reported |
|---|---|---|
| Order in printf | `%s` and `%1$s` are compared by position and type | A position that is missing or has another type |
| Colon names in `laravel` | `:word` after a letter or digit, or with a name the source does not have | A source name that is missing, with a near miss as its fix |
| Plural simplified | Source plural, target plain `{count}`, in a language whose only plural category is `other` | Other languages: Warning from `plural-categories`. The argument is gone: Error. An exact form such as `=0` is gone: Info |
| Plural added | Source plain `{count}`, target plural on the same name | Categories the target language lacks, as [above](#language-profiles) |
| Gender choice | Only `other` is left | Some branches left, others gone: Warning. The choice is gone: Info |
| Any other select | | Only `other` is left, or some branches are gone: Warning. The choice is gone: Error |
| Plural suffix keys | `missing-translation` for a form the target language does not have | Forms it needs |
| Regional language | `missing-translation` when the project has the base language and the framework falls back to it | All missing keys, if the framework does not fall back. Option `regionFallback`: `auto`, `on`, `off` |
| Empty text | A source and target that are the same spaces. A target that is empty because the source is | An empty source: one Info, on the source |
| Outer whitespace | No space after full-width punctuation where the source has one after `:` or `,` | Other differences |
| Same text as the source | Text made only of placeholders, characters that are not letters, and the pack's [shared words](../language-packs/design.md#shared-words-and-word-endings) | Everything else, as Info |
| Preferred term | The term with an ending or in a compound the [pack](../language-packs/design.md#shared-words-and-word-endings) allows | Term not found: Warning when the pack has `endings`, even an empty list. Info without |
| Forbidden term | | With a translation for the language: Warning. Without one, in a translation: Info, because the word can mean something else there |

A select counts as a gender choice when all its selectors are gender names (`male`, `female`, `masculine`, `feminine`, `neuter`) or `other`. Placeholders inside the remaining branches are always compared.

These cases change what is found, so the `compatible` preset has them too: it keeps today's severities for real problems, not today's false positives.

## Fixes

A `Fix` has a title, a safety level (`Safe` or `Review`) and edits of entry, language, range and new text. `FixEngine`:

1. Checks that the value is the one analyzed. If not, it analyzes again rather than guessing.
2. Applies the edits in memory, last position first. With several fixes, overlapping ones wait for the next pass, up to a fixed limit.
3. Analyzes the changed entry and drops the fix if its finding stays, or if it adds one of equal or higher severity.
4. Sends accepted edits to the workspace as one group, through the same path as a manual edit. Undo, permissions, dirty state and approval withdrawal therefore need no new code.

If a fix changes the source text, translations are marked for review by the existing rules, and the preview says how many.

### Fix & Verify

The button is in the Issues panel header, with the number of fixable findings, and on each rule group. It opens one dialog through the `DialogManager`:

```text
Fix & Verify                                          3 of 27
cart.items · fr · placeholder-mismatch             Safe fix
Source    {{count}} items
Now       {count} éléments
Fixed     {{count}} éléments

[Apply & next]  [Skip]          [Apply all safe (19)…]  [Close]
```

```mermaid
flowchart LR
  Q[Next finding] --> A{Choice}
  A -- Apply & next --> E[Apply and check<br/>the entry again]
  E -- fixed --> Q
  E -- not fixed --> B[Restore the text,<br/>say why, stay]
  B --> A
  A -- Skip --> Q
  A -- Apply all safe --> L[List old and new text,<br/>then apply and check]
  L --> Q
  Q -- none left --> V[Check the project<br/>and show the summary]
```

- The check runs before applying (step 3 above) and again on the workspace value afterwards. The second one catches a rule or plugin edit that changed something in between.
- *Apply all safe* never includes `Review` fixes. They stay in the queue, so after it only those are left to go through one at a time. A fix that fails its check is left out and listed.
- *Apply & next* is one undo step per fix, and *Apply all safe* is one step in total.
- One edit can solve or change other findings, so the queue is rebuilt for the edited key after each step. Skipped findings do not return in the same session.
- With several suggestions, as for spelling, the user chooses one before applying. Findings without a fix are not in the queue; the summary counts them and links to the Issues panel.
- Enter applies and moves on, and each result is announced to screen readers. Closing early keeps what was applied.

## Configuration

`.toucan/analysis.json`:

```json
{
  "version": 1,
  "preset": "recommended",
  "dialect": { "id": "i18next", "prefix": "{{", "suffix": "}}" },
  "rules": {
    "untranslated-copy": { "severity": "info", "options": { "allow": ["OK", "Email"] } },
    "button-length": { "type": "max-length", "severity": "warning", "options": { "max": 24 } }
  },
  "overrides": [
    { "languages": ["en-GB"], "rules": { "punctuation-spacing": { "enabled": false } } },
    { "keys": ["legal.**"], "rules": { "end-punctuation": { "enabled": false } } }
  ],
  "languages": { "id": { "punctuation": { "quotes": ["“", "”"] } } },
  "languagePacks": { "id": { "pack": "toucan.id", "version": "1.1.0", "sha256": "…" } },
  "suppressions": [
    { "rule": "untranslated-copy", "key": "brand.name", "language": "id", "reason": "Product name" }
  ]
}
```

Layers, later wins: rule defaults, preset, user defaults (`project-defaults.json`, only when the project has no `analysis.json`), `validationRules` in `toucan.tproj`, `rules`, then `overrides` in order. Each field merges on its own.

- **Presets** are `compatible` (today's eight rules and severities, without the [known false positives](#correct-translations)), `recommended` and `strict`. A project with no file uses `compatible`, plus the new syntax findings as Warnings. A new project gets `recommended`.
- **Accepting the baseline**: choosing `recommended` or `strict` lets newly recognized placeholder errors count as Error.
- **Existing projects**: nothing moves on open. The first rule change or pin made in Project Properties writes `analysis.json`, with the settings in effect, including the user's defaults. The manifest's `validationRules` stays as it is, so older builds keep their settings.
- **Errors**: a broken file or a higher `version` is reported and never overwritten. Analysis continues with the lower layers, and the run counts as [incomplete](../toucan-1.1.md#when-findings-block-something).
- The file gets a JSON schema next to `toucan.tproj.schema.json` and a row in the [compatibility policy](../../compatibility.md).
- Patterns use a time limit, as custom regex rules do now. A timeout is reported instead of being skipped silently.

An override can name `languages`, `keys` and `files`. A suppression can add `file` when two files have the same key. [Structure tools](../structure-tools/design.md#applying) update exact keys here when a key is renamed, moved or deleted.

`languagePacks` is optional and [pins pack versions](../language-packs/design.md#pins), so every machine uses the same language data.

`AnalysisConfigResolver` takes the layers as values. One small reader finds the file from a folder. `ProjectService` is not involved.

## File style

`FileStyleResolver` returns a `FileStyle` for one file. It replaces `ProjectService.EffectiveOptions` and the copies of that merge. The order stays: file, project, detected, defaults. The older `TextEncoding`, `LineEnding` and `InputEncoding` are read into the project layer and still written, so older builds work. `ResourceOptions` stays the stored and public type.

`IFileFormatter.Format(content, style)` is a format capability that returns new content without reading or writing files. Three rules apply:

- Parsing the output gives the same entries, metadata and order-independent structure as the input. The formatter checks this and refuses otherwise.
- Formatting twice gives the same bytes.
- A format that cannot keep something, such as comments in YAML, does not offer formatting.

Start with JSON, i18next, ARB and `.properties`, which already edit in place. Encoding and line endings work for any text format that round-trips. The save paths then call the resolver, and `ProjectTextFormat`'s second write goes away once writers apply encoding and line endings themselves. Java `.properties` keeps its Latin-1 handling.

`TranslationOrder` describes the editor and BabelEdit import, while `ResourceOptions.Order` describes the file. They stay separate, and the UI labels say which is which. `.editorconfig` can become a lower style layer later; it is not part of this spec.

## Hosts

- **Card**: one list of findings, with the range underlined and the preferred fix as a button and a keyboard action. *Show placeholder warnings* becomes a display filter for the Syntax category on the card.
- **Issues panel**: groups by rule or key, *Fix* on a finding, [*Fix & Verify*](#fix--verify), *Suppress…* with a reason, and *Dismiss*. AI findings appear in the same list, with `Review` fixes.
- **Machine translation**: suggestions are analyzed before they are applied ([language packs](../language-packs/design.md#machine-translation)).
- **Settings**: rule options from the schema. Project Properties gets an Analysis page with the preset, dialect and its reason, and overrides.
- **CLI**:

```text
toucan lint [folder] [--fix] [--dry-run] [--rule id] [-l|--lang tag] [--background] [--json|--sarif]
toucan format [folder] [--check] [--json]
```

`lint` exits 0 when there are no errors, 1 with errors, and 2 when the analysis could not be completed. `--background` adds spelling and background analyzers. `--fix` applies safe fixes only and saves through the normal save path. `toucan check` runs the same engine and keeps its exit codes of 0 and 1; an incomplete run exits 1.

## Plugins

### Contract

Everything here is new in `Toucan.Plugins.Abstractions`. A plugin registers an analyzer with `context.AddAnalyzer(analyzer)`, using the existing `validation` capability.

```csharp
public interface IAnalyzerRule
{
    AnalyzerDescriptor Descriptor { get; }   // Id, Name, Category, DefaultSeverity, Scope, Options, Replaces
    void Analyze(AnalysisContext context, IFindingReporter report, CancellationToken cancellationToken);
}

public interface IBackgroundAnalyzer         // slow or online checks
{
    AnalyzerDescriptor Descriptor { get; }
    Task AnalyzeAsync(AnalysisContext context, IFindingReporter report, CancellationToken cancellationToken);
}
```

`AnalysisContext` is read-only:

| Member | Content |
|---|---|
| `Entries` | What the scope asks for: one key in its languages, or the whole project |
| `SourceLanguage`, `Glossary` | Project information |
| `Parse(entry)` | The parsed message in the file's dialect, from the shared cache |
| `Language(tag)` | The language profile |
| `Options` | Typed values for this rule, key and language, after all configuration layers |

A plugin analyzer then looks like this:

```csharp
public void Analyze(AnalysisContext context, IFindingReporter report, CancellationToken cancellationToken)
{
    foreach (var entry in context.Entries)
        foreach (var text in context.Parse(entry).TextNodes)      // prose only, never placeholders
            if (text.Value.IndexOf("e-mail", StringComparison.Ordinal) is >= 0 and var at)
                report.Add(entry, "preferred-spelling", new TextRange(text.Start + at, 6), "Write \"email\".",
                    Fix.Replace("Write email", "email", FixSafety.Safe));
}
```

### Host changes

| Area | Change |
|---|---|
| `IPluginContext` | `AddAnalyzer` for both kinds, each with a default implementation that throws, as `AddSourceAdapter` has |
| `PluginContext` | Checks the `validation` capability, the ID prefix (`<plugin id>.`), and the option schema. IDs share one set with `AddValidationRule` |
| `PluginHost` | Registers the analyzer with its plugin ID, so findings and failures name the plugin. Adds it to the reserved IDs and to `toucan plugins list` |
| `BuiltInModule` | Counts analyzers as rules |
| `ConfigFieldType` | Adds `TextList` at the end of the enum, with support in the settings form, validation and the in-memory test configuration |
| `Toucan.Plugins.Testing` | Records analyzers and runs one on sample texts: findings, ranges, options, and the text after a fix. It uses the real parser; a test passes the language profile it needs |
| Settings, Plugins page | Lists each plugin's analyzers and links to their options |

Analyzer options are stored in `analysis.json`, because the team shares them. `SetConfiguration` stays for the plugin's own settings. A `Secret` field is refused in an analyzer schema: an analyzer that needs a key reads it from the plugin's secrets. The schema version is stored beside the options, and `ConfigMigration` upgrades them in memory.

### Running plugin analyzers

- **Threads.** Calls can run at the same time on background threads, so an analyzer keeps no state between calls.
- **Failures.** An analyzer that throws is reported by name and skipped for that run. A plugin runs inside Toucan, so code that ignores cancellation cannot be stopped. After the time limit its results are ignored and it stays off until restart.
- **Fixes.** Edits may change values of the analyzed key only, not keys or files. They go through the same verification. Verification shows that the finding is gone, not that the meaning is right, so *Apply all safe* lists plugin fixes with the plugin's name.
- **Background analyzers.** They run from *Check project* or `toucan lint --background`, and are off by default. One that sends text elsewhere declares its hosts in the manifest's `network` block, which the trust prompt shows.
- **Trust.** Nothing changes: plugins come from the plugins folder and need trust. `toucan lint` takes `--allow-plugin`, as `toucan check` does.

### Analyzer not available

A project can name `acme.style` in `analysis.json` while the plugin is missing, off or not trusted. Toucan keeps the settings and shows one notice with the analyzer ID. If the project sets it to Error, the run counts as [incomplete](../toucan-1.1.md#when-findings-block-something): `toucan lint` exits 2, and strict approval and push wait. Otherwise CI could pass because a check silently did not run. IDs in the older `validationRules` are ignored when missing, as today.

### Existing rules

`IValidationRule` and `ValidationResult` are frozen in plugin API 1.0 and stay. An adapter turns each old result into a finding with no range, and `SuggestedFix` into a whole-value `Review` fix. Old rules run on the whole project when the project is checked, and on the card's entries while typing, as now.

A plugin can move a rule to an analyzer under the same ID, and users keep their switch and severity. The new build needs the new plugin API, so a plugin that must also support Toucan 1.0 keeps its older build for it.

### Version number

The next plugin API is **1.1**, as the compatibility policy says. The 0.23 to 0.26 previews also built plugins with `apiVersion` 1.1 to 1.3, and the current check stops refusing them too early:

- `PluginApi.IsPreviewNumbering` only applies while the host's own minor is lower. Once the host is 1.1, a preview plugin that declares 1.1 passes. The same happens later with 1.2 and 1.3.
- Such a plugin references `Toucan.Plugins.Abstractions` 1.1.0.0, which can bind to the new assembly. It would then load against an API it was not built for.

The existing `minHostVersion` field tells them apart, so the manifest needs no new field:

| Manifest | Toucan 1.1 |
|---|---|
| `apiVersion` 1.0 | Loads, as today |
| `apiVersion` 1.1, `minHostVersion` 1.1.0 or later | Loads if the host is new enough |
| `apiVersion` 1.1 to 1.3, `minHostVersion` missing or below 1.1.0 | Refused as a preview build. The message says to rebuild, or to set `minHostVersion` if the plugin is already built for the new API |

The rule stays for 1.1, 1.2 and 1.3, and ends at 1.4. It guards against old builds, not against an author who edits the manifest of one by hand.

Toucan 1.0 refuses a real 1.1 plugin as well, which is correct, but its message starts by calling the plugin a preview build. It also says to update Toucan if the plugin needs a newer one, so 1.0 does not have to change.

Before publishing, check whether a preview `Toucan.Plugins.Abstractions` 1.1.0 is on NuGet. A published version cannot be replaced, so the new package would then start at 1.1.1 or higher.

### Later

Plugins cannot add dialects in 1.1. The type is still public to read, and can open up once the built-in ones have settled. Until then a project can adjust delimiters in `analysis.json`. Language data does not need a plugin: it comes from [language packs](../language-packs/design.md#plugins), which plugin analyzers can read through the profile.

## Performance

- Parsed messages are cached by text and dialect, with a size limit.
- An edit runs `Entry` rules for that key and updates indexes for `Project` rules such as `duplicate-key`. This also addresses the whole-project validation after each edit in [QA-02](../../known-bugs.md#qa-02).
- Runs can be cancelled. The card keeps its 300 ms typing pause.
- A test compares incremental results with a full run after random edits.

## Alternatives considered

- **Better messages in the current rules.** It would fix the first example but leave four placeholder definitions, no positions and no safe way to fix.
- **More regular expressions per framework.** Nested ICU, quoting and broken text need a parser.
- **All settings in `toucan.tproj`.** One file fewer, but it ties analysis to the manifest again, and a plain folder in CI could not be configured.
- **An external linter or LanguageTool.** Grammar checking is useful but needs a Java server or sends text away. It could be a plugin with a background analyzer.
- **Rule code in `.toucan/rules/`.** It would run code from any project someone opens. Installed plugins already have a trust step.
- **Fix on save.** It changes text nobody looked at and withdraws approvals as a side effect.
