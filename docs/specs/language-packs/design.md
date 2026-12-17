---
title: "language-packs: design"
status: planned
updated: 2026-12-14
summary: "Pack file format, how the analyzer layers CLDR, pack and project data, the pack store and pins, spelling order, the signed catalog with updates, and checks on machine translation results."
---
# Design: language packs

Requirements: [requirements.md](requirements.md). Work order: [tasks.md](tasks.md). Shared rules: [Toucan 1.1 overview](../toucan-1.1.md).

## Overview

```mermaid
flowchart LR
  S[Pack sources<br/>in this repo] --> B[Build and test]
  B --> E[en and id<br/>inside Toucan]
  B --> C[Signed catalog<br/>and pack files]
  C --> U[Pack updater]
  F[Pack from a file] --> T[Pack store]
  U --> T
  E --> R[Pack resolver]
  T --> R
  P[Pins in<br/>analysis.json] --> R
  D[CLDR base] --> L[Language profile]
  R --> L
  L --> A[Analyzer rules]
  M[Machine translation<br/>result] --> A
  A --> X[Findings and fixes]
```

| Part | Project | Why there |
|---|---|---|
| `LanguageProfile` type | `Toucan.Plugins.Abstractions` | Plugin analyzers read it ([analyzer design](../analyzer/design.md#overview)) |
| CLDR base, pack reader, `en` and `id` | `Toucan.Core.Common` | Modules and Core both use it |
| Rules that read packs | `Toucan.Modules.Validation`; `local-spelling` in `Toucan.Core` | With the other rules; spelling needs the Hunspell service |
| Store, resolver, catalog, updater | `Toucan.Core/LanguagePacks/` | Shared by the desktop and CLI |
| Pages and notices | `Toucan.Avalonia` | |

The analyzer engine still reads no files and makes no requests. The host resolves the packs first and passes profiles in as part of `AnalysisInput`.

## Pack format

A pack is a ZIP file named `<pack id>-<version>.toucanlang`:

| File | Content |
|---|---|
| `pack.json` | Manifest |
| `profile.json` | Punctuation, quotes, spacing, word boundaries |
| `mistakes.json` | Common mistakes and their corrections |
| `words.json` | Shared words, word endings and compounds |
| `samples.json` | Correct and incorrect sentences with the expected findings |
| `spelling/<name>.aff`, `.dic` | Optional Hunspell dictionary |
| `licenses/` | Licence text for each source of data |

```json
{
  "format": 1,
  "id": "toucan.id",
  "version": "1.0.0",
  "name": "Indonesian",
  "language": "id",
  "regions": [],
  "minToucan": "1.1.0",
  "authors": ["Toucan contributors"],
  "license": "CC0-1.0",
  "sources": [{ "id": "eyd-v", "title": "Ejaan Bahasa Indonesia yang Disempurnakan, edition V" }]
}
```

The licence above is an example. IDs starting with `toucan.` are accepted only from Toucan itself or its signed catalog.

### Common mistakes

```json
{
  "id": "di-mana",
  "match": "dimana",
  "replace": ["di mana"],
  "message": "The preposition \"di\" is written apart from the word that follows.",
  "source": "eyd-v",
  "severity": "warning"
}
```

- `match` is a word or phrase. It matches whole words, ignores case, and the correction keeps the case of the original (`Dimana` becomes `Di mana`).
- `pattern` can replace `match` for what words cannot express. It is a regular expression run with .NET's non-backtracking engine, which rejects lookarounds and backreferences, so matching time stays linear.
- `except` lists phrases in which the match is correct.
- `regions` limits an entry, for example to `en-GB`.
- `severity` is `info` or `warning`. `"default": false` keeps an entry off until a project turns it on.
- `fix` is `review` unless the entry says `safe`. `safe` is honoured only for packs from Toucan, so *Apply all* never applies replacements from a file someone sent.

An entry ID never changes meaning or gets reused, because projects store it.

### Shared words and word endings

`words.json` tells rules what is normal in the language, so that correct text is not reported:

```json
{
  "shared": { "en": ["Audit", "Editor", "Email", "Folder", "Framework", "Menu", "OK"] },
  "endings": ["ku", "mu", "nya"],
  "compounds": false
}
```

- `shared` lists words that are the same in this language and in the named source language. A text made only of them is not reported as untranslated.
- `endings` can follow a glossary term, so `akunmu` contains `akun`. Only listed endings count: `akuntansi` does not contain `akun`.
- `compounds` allows a term at the start or end of a longer word, as in German `Benutzerkonto`.
- With `endings` present, a missing glossary term is a Warning. An empty list is for languages that add nothing to words.
- A language that changes the word itself, such as Polish `konto` and `kontem`, is not covered by endings. Such a pack leaves `endings` out, and the glossary finding stays Info.

Each shared word and ending needs a sample, like a common mistake. The list above is an example for the reviewer, not the final content.

### Limits

| Item | Limit |
|---|---|
| Pack file, and its unpacked size | 40 MB, 80 MB |
| Files | 64, with names from the table above only; no links, absolute paths or `..` |
| `.aff`, `.dic` | 4 MB and 32 MB, as `DictionaryRegistry` uses now |
| Common mistakes, shared words | 5,000 each |
| Endings | 200 |
| One pattern | 512 characters |

### Versions

Packs use `major.minor.patch`, with a meaning for the person reading the findings:

| Change | Means |
|---|---|
| Patch | Fewer false positives, better messages or corrections. No new checks |
| Minor | New checks or a new dictionary |
| Major | Checks removed, or defaults changed |

`format` is the file format. A Toucan that does not know a pack's `format`, or is older than `minToucan`, does not install it and stays on the newest version it can read.

## How the analyzer uses a pack

### Layers

The profile for a language is built from these layers, later wins, field by field:

1. Neutral base.
2. CLDR data for the language: plural categories and direction. A pack cannot change these.
3. The pack's data for the base language, then for the region.
4. `languages` in the project's `analysis.json`.

Lookup is the same as for [profiles](../analyzer/design.md#language-profiles): `en-GB`, then `en`. Scripts are never crossed, so `zh-TW` can use a `zh-Hant` pack but not a `zh-Hans` one. Only one pack is active per language: the pinned one, else the user's choice, else Toucan's.

### Rules

| Rule | Data from the pack |
|---|---|
| `punctuation-spacing`, `quotes`, `end-punctuation`, `repeated-words` | `profile.json`. Off for a language whose pack has no data for it |
| `common-mistakes` (new) | `mistakes.json`. The finding's code is the entry ID |
| `local-spelling` | The dictionary, when no other applies ([spelling](#spelling)) |
| `glossary` | Word boundaries, endings and compounds |
| `untranslated-copy` | Shared words |

Packs add data to rules that exist. They do not add rules, so switches, severities and options stay in one place. One entry is turned off like this:

```json
"overrides": [
  { "languages": ["id"], "rules": { "common-mistakes": { "options": { "off": ["di-mana"] } } } }
]
```

If two rules report the same words, the more specific one is shown. A common mistake replaces the spelling finding for the same range. A project's glossary wins over a pack: text that matches a preferred term is not reported by `common-mistakes`.

Rules read only `TextNodes`, so placeholders and tags are never matched. A match may not cross one. Fixes are text edits and go through the normal [verification](../analyzer/design.md#fixes).

The source language is checked too. Fixing a source text marks its translations for review, as any source edit does, and *Fix & Verify* says so first.

### Plugins

A plugin analyzer reads the active profile through `AnalysisContext.Language(tag)`, including what the pack added. It does not see mistake lists, word lists or dictionaries. Built-in rules get those through an [internal interface](../analyzer/design.md#rules). Plugins cannot contain packs in plugin API 1.1.

## Store and versions

```text
<user data>/Toucan/language-packs/
  state.json                  chosen pack per language, catalog sequence, update results
  toucan.id/1.0.0/            unpacked pack
  toucan.id/1.1.0/
```

- The folder is user data, so packs also update where Toucan cannot replace itself, such as `.deb` and `.rpm` installs.
- A pack is unpacked to a temporary folder, checked, then renamed into place. `state.json` is written last. A crash leaves the old version active.
- A second Toucan or CLI process may be running. Changes take a lock file, and version folders are never edited after they are written.
- Each version folder keeps a list of file hashes, checked on load. A changed file makes the pack unavailable, with *Install again*.
- The active version, the previous one, and versions a project pinned in the last 90 days are kept. Others are removed after an update.
- `en` and `id` are embedded as the same pack files that are published, so their hashes match a pin. The newest usable version wins between the embedded and the installed one.

## Pins

```json
"languagePacks": {
  "id": { "pack": "toucan.id", "version": "1.1.0", "sha256": "…" }
}
```

- The pin lives in `.toucan/analysis.json`, so it is reviewed and shared like the rules.
- A pinned project uses exactly that version, even when a newer one is installed. Other projects are not affected.
- If the pinned version is missing, the desktop offers to download it. Until then the language uses its neutral checks, and the run counts as [incomplete](../toucan-1.1.md#when-findings-block-something). This matches [an analyzer that is not available](../analyzer/design.md#analyzer-not-available).
- *Pin current versions* and *Update pins…* are in Project Properties. *Update pins…* runs both versions and shows which findings appear and disappear before it writes anything.
- A project without pins uses what is installed. `toucan lint` prints the packs and versions it used, also in JSON and SARIF, so two different results can be explained.

## Spelling

`DictionaryRegistry` stays as it is, with its `registry.json` and the hash-based IDs that projects already store. The dictionary for a language is chosen in this order:

1. The dictionary assigned in the project, as today. If it is missing, Toucan says so and uses no other.
2. An imported dictionary for the locale or its fallback, as today. With several matches, Toucan asks, as today.
3. The active pack's dictionary.

Project and personal word lists apply to all three. `SpellingText` moves to the analyzer's parser, and `local-spelling` then also runs in the CLI with `toucan lint --background`. The CLI leaves out personal words.

Before a dictionary goes into a pack, its source, version, licence and hashes are recorded in `third-party/`, as was done for the engine. A dictionary under a licence that does not fit stays an import.

## Catalog and updates

### Publishing

1. Sources live in `language-packs/<language>/` in this repository, beside the analyzer that tests them.
2. CI builds each pack the same way every time (fixed order and timestamps), so equal sources give equal hashes. It checks the schema and runs the samples and the review set.
3. A release workflow creates a draft in the packs repository with the new pack files, `catalog.json` and `catalog.json.sig`, then publishes it. Files of older versions stay in their own releases.

```json
{
  "format": 1,
  "sequence": 12,
  "published": "2027-03-01T09:00:00Z",
  "packs": [
    {
      "id": "toucan.id", "language": "id", "name": "Indonesian",
      "versions": [
        { "version": "1.1.0", "format": 1, "minToucan": "1.1.0", "release": "r12",
          "file": "toucan.id-1.1.0.toucanlang", "size": 48211, "sha256": "…",
          "notes": "12 new common mistakes.", "withdrawn": false }
      ]
    }
  ]
}
```

### Checking

- The catalog URL is fixed in Toucan: the latest release of the packs repository. Pack URLs are built from `release` and `file`, so a catalog cannot send Toucan to another host. Redirects are limited to GitHub's download hosts. The app updater gets the same limit before rc.2 ([auto-update](../auto-update/design.md#download-and-verify)), and packs reuse it.
- The check runs at startup, at most every 20 hours, as the app's own check does. It has its own setting, its own time of the last check and its own errors, so turning off app updates later does not turn off pack updates. The first start of 1.1 is different: if the app check is already off, packs start with Off too. Otherwise an update would start requests that the user had turned off. The CLI never checks by itself.
- `catalog.json.sig` is an ECDSA P-256 signature, checked against the pack keys in Toucan. Two keys can be accepted at once, so a key can be replaced. A Toucan that knows only an old key gets no more catalogs. It keeps its packs, and the Language packs page says to update Toucan. App updates keep one key. The shared check takes the accepted keys from its caller.
- A catalog with a lower `sequence` than the last accepted one is refused. This stops an old signed catalog from bringing back a faulty pack.
- The two files come from two requests, so a release published in between gives a wrong signature. Toucan tries once more, then keeps what it has.

`UpdateDownload` is split first. The signed download with its size limit, hash check and temporary file becomes a shared part. The app updater and the pack updater each keep their own rules for names, versions and keys.

### Applying

| Setting | What happens |
|---|---|
| Off | No check. Installing from a file still works |
| Notify (default) | A notice names the packs, with *Update*, *What changed* and *Later* |
| Update automatically | Installed packs update in the background. One quiet notice says what changed |

Rules for every update:

- It covers packs that are installed or embedded. A language without a pack is offered in Project Properties and in the Languages panel, never installed by itself.
- It applies between analysis runs. A run in progress keeps the profiles it started with, and open cards are then checked again.
- Pinned projects do not change.
- When the only newer version needs a newer Toucan, there is no notice. The Language packs page says so.
- An app update can bring newer embedded packs. They follow the same rules: pins and *Use previous version* stay, and the notice after the update names the packs that changed. This also happens with the setting on Off, because nothing is downloaded.
- Before a pack becomes active, its samples run. If one fails, the old version stays and the failure is logged under `Toucan.LanguagePacks`.
- *What changed* shows the notes and, for the open project, the number of new and removed findings.
- *Use previous version* keeps that version until a newer one than the rejected one is published.
- `withdrawn` marks a faulty version. Toucan stops offering it, and tells users who have it which version to use. It does not remove it, so pinned projects still run, with a warning.

Packs installed from a file have the label *Not from Toucan*. They are never updated automatically.

## Machine translation

The flow is the same for DeepL, Google, Microsoft, AI and webhooks, and providers do not change:

1. **Before sending**, placeholders are protected with the analyzer's parser and the file's dialect ([analyzer design](../analyzer/design.md#messages-and-dialects)).
2. **After receiving**, placeholders are restored, and the result is analyzed as if it had been typed.
3. **In the [Pre-translate preview](../../pretranslation-preview.md)**, each row shows its findings. *Fix safe findings* is a switch in the dialog, off by default, and the fixed text is shown in the row.
4. ***Apply translations*** leaves out rows with Error findings and says how many. A switch, *Include rows with errors*, applies them too. Applied values still need review, as today.

`toucan translate` prints the same findings. AI analysis stays separate: its findings are in the same list, marked as AI, and they replace no pack finding.

A suggestion from translation memory gets the same checks, because an old translation can contain the same mistakes.

## Desktop and CLI

- **Settings → Language packs**: one line saying that packs check translations and do not change the language of the menus, then installed packs with version, source, licence and dictionary, the update choice, *Check now*, *Install from file…*, *Use previous version* and *Remove*. The dictionary library moves here from Project Properties because it is shared by all projects.
- **Project Properties → Analysis**: for each project language, the active pack, pins, and checks turned off. The project's spelling choices and words stay in Project Properties.
- **Finding**: the details name the pack, version and source, with *Turn off this check in this project*.
- **Logs and feedback**: pack IDs and versions, the last check and its result. No text.

```text
toucan lang list
toucan lang install <language or file> [--version v]
toucan lang update [--check]
toucan lang restore [folder]      installs the pinned versions, for CI
toucan lang remove <pack id>
toucan lang test <pack folder or file>
```

`restore` downloads only versions whose hash matches the pin. A CI job runs `toucan lang restore`, then `toucan lint`. A pinned pack that is not from Toucan must be installed from its file first.

## Security

| Risk | Answer |
|---|---|
| Changed download or host | Signature on the catalog, hash and size on each pack |
| Old catalog replayed | Sequence number |
| Blocked updates | Nothing breaks; *Last checked* shows the date |
| Harmful archive | Limits, allowed file names, checked paths |
| Slow patterns | Non-backtracking engine, entry limits, the analyzer's time limit |
| Wrong correction | `review` by default, verification, one undo step, turning off one entry |
| Leaked pack key | Cannot sign app updates. Replaced in an app release; packs stay data only |

## Testing

- **Format**: each limit, unknown files, a newer `format`, a broken manifest, paths outside the pack.
- **Samples**: every entry of `en` and `id`, run in CI with the real analyzer.
- **Review set**: real open-source translations with a compatible licence. A fluent reader marks each finding right or wrong. An entry below 95% is off by default.
- **Store**: a crash at each step, two processes, a changed file, going back, cleanup with pins.
- **Catalog**: wrong key, changed catalog, lower sequence, wrong hash or size, foreign redirect, unknown `format`, withdrawn version.
- **Pins**: same findings on two machines, a missing version, *Update pins…* with no write on cancel.
- **Spelling**: existing registries and project settings give the same dictionary as before.
- **Machine translation**: each provider with a fake handler gives the same findings for the same text.

## Alternatives considered

- **Language data only inside Toucan.** Simplest, and where this starts. But one wrong entry would wait for an app release, and each language would make the app larger.
- **Packs as plugins.** They would need trust, an assembly and a developer for what is a word list. Data-only packs can also be tested and compared automatically.
- **Packs as releases in this repository.** `ReleaseFeed` reads the newest 30 releases and skips tags that are not versions. Pack releases would take those places, also for Toucan 1.0 installs that cannot be changed any more.
- **NuGet or npm as the feed.** It brings a package client and account for a few small files.
- **Always the newest pack, no pins.** CI results would change without a commit.
- **LanguageTool.** It covers grammar, but needs a Java server or sends text away. It could be a plugin with a background analyzer.
