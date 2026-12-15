---
title: "Toucan for Professional Translators"
status: active
updated: 2026-12-14
summary: "Dedicated guide for professional translators and localization specialists: CAT-style workflows, translation memory, metrics, quality checks, and client exchange."
---
# Toucan for Professional Translators

Software localization often forces linguists to juggle unfamiliar developer formats (JSON, YAML, PO, RESX, ARB, XLIFF), where accidental syntax errors or broken placeholders can cause application crashes.

**Toucan** provides Computer-Assisted Translation (CAT) workflows for software localization, with Translation Memory, quality assurance, live metrics, and keyboard shortcuts. It handles file formatting, encodings, and saving.

---

## 1. Source-First Workspace & Productivity Metrics

### Two-Column Segment Layout
In wide windows, Toucan formats translation cards with a dedicated **source-first two-column layout**:
- **Left Column:** Source language text, locked against accidental overwrites.
- **Right Column:** Active target language input field.
- **Above:** Clean key path, developer comments, and context notes.

In compact or split-screen windows, cards stack vertically with distinct source and target fields.

### Live Character and Word Counts
Accurate metrics are critical for software UI constraints (e.g. character limits on buttons, banners, or mobile screens) as well as translation billing:
- When a target field is focused, Toucan displays live **Unicode scalar character counts** and **whitespace-delimited word counts** directly in the card header.
- Counters update in real time as you type, helping you avoid UI text truncation before the code is built.

---

## 2. Translation Memory (TM) & Segment Reuse

Toucan uses local Translation Memory with trigram fuzzy matching.

### Inline Ghost Suggestions
When you navigate to an empty target segment:
1. Toucan searches your Translation Memory in the background.
2. If a match meets your configured threshold (e.g., 75% similarity), the suggested translation appears directly inside the input box as **faint ghost text**.
3. Press <kbd>Tab</kbd> to accept the suggestion instantly.
4. Continue typing to dismiss or adapt the suggestion.

### Suggestion Provenance
Suggestions in the Inspector panel clearly identify their origin:
- **100% Exact Match:** Identical source text from a previous verified project.
- **Fuzzy Match (%):** Close match with similarity percentage and highlighted diff.
- **MT / AI:** Clearly labeled when sourced from an optional machine translation provider.

### TMX Import & Export
You are never locked into Toucan. You can import existing industry-standard **Translation Memory eXchange (`.tmx`)** files or export your project's memory to share with other CAT tools (SDL Trados, memoQ, Phrase, Lokalise, etc.). Use **Tools → Translation Memory** (Learn from This Project, Import TMX…, Export TMX…) and the Translation Memory panel to manage stored units, set matching thresholds, or clear segments.

---

## 3. Keyboard-Driven Review & Approval

Use these shortcuts to review translations while keeping focus in the target field:

### Rapid Review Cycle
- Press <kbd>Ctrl/Cmd+Enter</kbd> (**Approve and Next**): Marks the current segment as **Approved**, saves the translation, and immediately advances focus to the next target field.
- **Retained Target Focus:** Focus does not jump to checkboxes, toolbars, or scrollbars; your cursor stays inside the text box across card boundaries and pagination pages, allowing you to review dozens of strings per minute without touching the mouse.
- Press <kbd>Ctrl/Cmd+Alt+→</kbd> (**Next Pending**): Skips already-approved segments and jumps directly to the next segment needing your attention.

### Review Mode
Click **Review** in the top navigation to filter your entire workspace down to unapproved, draft, or flagged items. This strips away completed work and allows you to focus exclusively on quality verification.

![Review filtered to unapproved or untranslated items, with approval checkboxes beside each translation](assets/screenshots/mode-review-light.png)

### Direct and Pipelined Workflows
Under **View → Workflow**, choose **Direct Editing** to just edit and save, with no Review or Audit stages, or **Pipelined (Edit › Review › Audit)** to work in stages like the review ribbon in a word processor. In the pipelined workflow, <kbd>Ctrl/Cmd+Alt+M</kbd> (**Next Stage**) moves from Editor to Review to Audit and back. An approval is withdrawn, and the row shows **Needs review**, when its source text or translation changes afterwards.

### Grouped Bulk Undo
If you perform a bulk operation (such as accepting pre-translation for a namespace, running Replace All on a terminology change, or approving a batch of strings), Toucan records the entire operation as a **single grouped undo step**. Pressing <kbd>Ctrl/Cmd+Z</kbd> restores all previous values, comments, and review timestamps in one action.

---

## 4. Linguistic QA & Syntax Protection

Software strings contain code variables, markup, and plurals. Breaking these causes runtime bugs. Toucan protects strings automatically:

### Placeholder & Variable Shields
Toucan detects and safeguards common software interpolation patterns:
- Named variables: `{{username}}`, `{count}`, `:user_id`, `${name}`
- Printf formats: `%s`, `%d`, `%1$s`

Other formats, such as `%.2f`, and XML / HTML tags, such as `<b>` or `<br/>`, are not checked yet. Compare them with the source yourself.

The **Issues** panel flags any segment where target placeholders do not match the source string.

### ICU Plurals & Complex Messages
For formats supporting complex plural forms (i18next, Flutter ARB, ICU MessageFormat):
- Standard plural suffixes (`_one`, `_other`, `_few`, `_many`, `_zero`) are grouped together logically in the tree.
- Complex ICU expressions (`{count, plural, one {# day} other {# days}}`) can be edited as whole strings. Nested plural and select messages are checked for required branches (`other`) and for arguments that match the source; see [terminology and validation](specs/v0.25-terminology-validation.md) for the supported syntax. Plural forms are not split into separate fields.

### Integrated Spell Checking
- Built-in spell checking runs completely offline using the **Hunspell** engine.
- Misspelled words are indicated with squiggly red underlines.
- Right-click or press the context menu key to choose suggestions, ignore the term, or add it to your project-specific or personal dictionary.
- Placeholders, code markup, and technical tokens are automatically excluded from spell checking.

---

## 5. Client & Team Review via Excel Spreadsheets

Not every client or subject matter expert has Toucan installed. Toucan supports offline review by exporting and importing spreadsheets:

### Exporting for External Review
1. Choose **File → Export to Excel…**
2. Select your dialect:
   - **Toucan Dialect:** Clean layout with Key, Source, Target languages, Comments, and Per-Language Approval columns.
   - **BabelEdit Dialect:** Compatible column layout for teams migrating from or collaborating with BabelEdit users.
3. Send the `.xlsx` file to clients or proofreaders. They can edit translations, update comments, or check approval checkboxes in Microsoft Excel, Apple Numbers, or Google Sheets.

### Importing & Reconciling Spreadsheets
1. Choose **File → Import from Excel…**
2. Toucan inspects the workbook and displays an **interactive diff preview**:
   - Lists new strings, modified translations, comment changes, and approval toggles.
   - Diagnoses any header mismatches or unrecognized columns before changing your project.
3. Review the preview and click **Apply Changes**. All spreadsheet edits merge into your native project with one-step undo support.

---

### Review translations from a vendor folder

Open your working project and choose **Project → Compare with Folder…**. Select the vendor’s copy. Toucan reads that folder without changing it.

1. Check the language pairs under **Languages**, especially if the vendor used a regional code such as `fr-CA`.
2. On a card, choose **Take** for one translation or **Take all** for every language on that card. You can undo either edit.
3. For a large delivery, open **Sync…** and select the languages and missing entries you want. Leave different text unchecked to keep existing translations until you review them individually.
4. Check placeholders and validation warnings, then save your working project.

## 6. Complete Data Privacy & Security

Confidentiality is a legal requirement for professional translators working under NDAs:

- **Offline-First:** Toucan does not require an internet connection or cloud account to edit, validate, search, or save translation files.
- **Zero Telemetry on Strings:** Your translation content is never uploaded, tracked, or used for model training.
- **Opt-In Machine Translation & AI:** All machine translation (Google, DeepL, Microsoft, Claude, OpenAI, Gemini) is **strictly off by default**. It only runs when you explicitly configure an API key and trigger a translation request.
- **Local Private LLM Support:** For sensitive projects under strict NDAs, you can connect Toucan to a local, air-gapped AI server (such as Ollama or LM Studio) running models entirely on your own computer.
- **Operating-System Key Encryption:** All provider and AI API keys are stored in your operating system's native encrypted credential store (Windows DPAPI; macOS/Linux AES-GCM with its key in the Keychain or Secret Service), never in plaintext or in your project folder.

---

## 7. Supported Formats

Toucan eliminates the need to maintain different editors for different programming languages:

| Ecosystem | Supported File Formats |
|---|---|
| **Web & JavaScript** | JSON (flat & namespaced/i18next), FormatJS catalogs, YAML |
| **Mobile (iOS & Android)** | iOS `.strings` (UTF-16 & UTF-8), Android `strings.xml` |
| **Flutter / Dart** | Flutter ARB (`intl_*.arb`, `app_*.arb`, `@key` metadata) |
| **.NET / Windows** | RESX (`Resources.*.resx`) |
| **GNU / Linux / PHP** | GNU Gettext PO (`.po`), Laravel PHP arrays (`lang/*.php`) |
| **Config & other** | TOML, INI (export only) |
| **Cross-Platform / Localization** | XLIFF 1.2 & 2.0 (`.xlf`), CSV, TSV, Java `.properties` |
| **Migration** | BabelEdit (`.babel`) project folders |

Each format loader and saver preserves original file encodings (UTF-8 with or without BOM, ISO-8859-1 Latin-1) and line endings (LF, CRLF) to avoid unwanted formatting changes in commits.
