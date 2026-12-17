---
title: "Toucan User Guide"
status: active
updated: 2026-12-14
summary: "Guide to using Toucan 1.0: opening projects, workflows, keyboard use, validation, machine translation, Compare with Folder, content sources, saving, updates and feedback."
---
# Toucan User Guide

Toucan is a cross-platform desktop editor designed for software translation and localization files. It runs natively on Windows, macOS, and Linux, providing a unified workspace to translate, review, and validate 15 resource formats without switching between text editors or risking file corruption.

---

## 1. Getting Started

### Opening a Project
Toucan works with your existing project directory:
1. **Drop a folder:** Drag and drop your project folder onto the Toucan welcome screen, or choose **File → Open Folder…** (`Ctrl/Cmd+O`).
2. **Framework auto-detection:** Toucan automatically detects common localization frameworks (including i18next, Flutter, Android, iOS, .NET RESX, Rails, Gettext PO, and Laravel) and configures the translation layout and language files for you.
3. **BabelEdit import:** If your folder contains a `.babel` project, Toucan detects it and offers to import its configuration, package mappings, descriptions, comments, and approval states into a native `toucan.tproj` manifest without altering the original `.babel` file.

Toucan 1.0 is measured for projects up to 20,000 translations (for example 2,000 keys in 10 languages). Larger projects open with a notice and are slower; see [known limitations](known-limitations.md#project-size).

When a project's files are added or removed outside Toucan, the next open picks them up: a new language or namespace file joins the project, and a deleted file is dropped with a warning.

### First-Run Setup & Guide
On first launch, Toucan presents a setup dialog where you can set your preferred source language (such as `en` or `en-US`), select your interface theme (System, Light, Dark, or custom accent colors), and optionally configure AI translation assistance. You can reopen the editing guide at any time from **Help → Editing Guide**.

---

## 2. Workspace Overview

The Toucan window consists of three main regions:

```
┌────────────────────────────────────────────────────────────────────────┐
│ Title Bar: Logo · App Mode (Editor/Review/Audit) · Palette · Window    │
├───────────────┬───────────────────────────────────────┬────────────────┤
│ Activity Bar  │ Translation Grid / Card View          │ Inspector      │
│ & Sidebar     │                                       │                │
│               │ [Key: app.title]                      │ · Statistics   │
│ · Explorer    │ Source (en): Hello World              │ · TM Matches   │
│ · Search      │ Target (es): [Hola Mundo            ] │ · Comments     │
│ · Issues      │                                       │ · Validation   │
│ · Source Code │ [Key: app.welcome]                    │                │
│ · Languages   │ Source (en): Welcome to Toucan        │                │
│               │ Target (es): [Bienvenido a Toucan   ] │                │
├───────────────┴───────────────────────────────────────┴────────────────┤
│ Status Bar: Project · Language · Filter · Notifications · Line Endings │
└────────────────────────────────────────────────────────────────────────┘
```

- **Activity Bar & Sidebar:** Switch between the **Explorer** (file/namespace hierarchy), **Search** (full regex search & replace), **Issues** (real-time validation findings), **Source Code** (code reference scanner), and **Languages** (manage project locales). Further panels cover **Translation Memory**, **Machine Translation** and the **Dictionary** (project glossary).
- **Translation Editor:** View strings either in a paged grid or infinite scroll. In wide windows, translation cards use a **two-column layout** with source on the left and target on the right. In narrower windows, cards automatically stack.
- **Inspector Panel:** Displays metadata for the focused translation segment, including character/word counts, developer comments, translation memory suggestions, and validation warnings.
- **Status Bar:** Shows current project information, encoding (UTF-8, BOM, Latin-1), line endings (LF, CRLF), and a **Notification History** flyout.

---

## 3. Editing Modes

Choose how a project moves from editing to sign-off under **View → Workflow**:

- **Direct Editing:** edit and save, like any text editor. There are no Review or Audit stages and no approval markers.
- **Pipelined (Edit › Review › Audit):** work in stages, like the review ribbon in a word processor. The stages appear in the title bar as Editor › Review › Audit. **View → Next Stage** (<kbd>Ctrl/Cmd+Alt+M</kbd>) moves to the next stage and returns to Editor after Audit.

The choice is remembered between sessions. New installs start with Direct Editing; installs that already used the pipelined workflow keep it. The tips on the Start screen say which workflow is on and switch to the other one. Switching to Direct Editing returns to Editor mode.

In the pipelined workflow, Toucan provides dedicated modes in the top navigation bar to match each stage:

### Editor Mode
Your primary working environment. All translated and untranslated strings are displayed. Focusing an empty target field automatically searches Translation Memory (TM) and displays the best matching suggestion as subtle ghost text. Press <kbd>Tab</kbd> to accept it immediately.

![Editor with the key explorer on the left, a placeholder mismatch in French and the inspector on the right](assets/screenshots/mode-editor-light.png)

### Review Mode
Designed for quality assurance and verification. Review Mode filters your view to items that are either untranslated, unapproved, or contain validation warnings. As you verify each segment, toggle its approval state or press <kbd>Ctrl/Cmd+Enter</kbd> to approve and move to the next item.

### Audit Mode
A strictly read-only inspection mode. All editing fields, buttons, and mutation shortcuts are disabled to prevent accidental modifications while inspecting translation history, author metadata, and approval timestamps.

### Zen Mode (<kbd>Ctrl/Cmd+Shift+Enter</kbd>)
Hides the sidebar, inspector, toolbar, and status bar, leaving only your translation cards in a focused view. Navigate between strings using <kbd>J</kbd> / <kbd>K</kbd> or <kbd>Ctrl/Cmd+Enter</kbd>.

---

## 4. Keyboard-Driven Workflow

Routine editing and review require no mouse interaction:

| Shortcut | Action | Description |
|---|---|---|
| <kbd>Ctrl/Cmd+Enter</kbd> | **Approve and Next** | Marks current translation approved and moves focus to the next target field. |
| <kbd>Ctrl/Cmd+Alt+→</kbd> | **Next Pending** | Jumps focus to the next untranslated or unapproved field. |
| <kbd>Tab</kbd> (or <kbd>Ctrl/Cmd+Alt+Enter</kbd>) | **Accept Suggestion** | Accepts the ghost-text translation memory suggestion into an empty field. |
| <kbd>Ctrl/Cmd+Shift+P</kbd> | **Command Palette** | Search and run any menu item, command, or plugin action. |
| <kbd>Ctrl/Cmd+/</kbd> | **Shortcut Sheet** | Displays a searchable reference of all keyboard shortcuts. |
| <kbd>Ctrl/Cmd+S</kbd> | **Save Project** | Saves all modified files atomically. |
| <kbd>Ctrl/Cmd+Z</kbd> / <kbd>Ctrl+Y</kbd> (<kbd>Cmd+Shift+Z</kbd> on macOS) | **Undo / Redo** | Full history navigation. Bulk actions undo as a single step. |
| <kbd>Ctrl/Cmd+Shift+Enter</kbd> | **Zen Mode** | Toggle distraction-free editing. |
| <kbd>F11</kbd> (<kbd>Ctrl+Cmd+F</kbd> on macOS) | **Fullscreen** | Toggle fullscreen. |
| <kbd>F7</kbd> | **Run Validation** | Validate the whole project. |
| <kbd>Ctrl/Cmd+Shift+T</kbd> | **Pre-translate** | Open the pre-translate dialog. |
| <kbd>Ctrl/Cmd+Alt+1</kbd> / <kbd>2</kbd> / <kbd>3</kbd> | **Editor / Review / Audit mode** | Switch application mode (pipelined workflow only). |
| <kbd>Ctrl/Cmd+Alt+M</kbd> | **Next Stage** | Cycle Editor → Review → Audit (pipelined workflow only). |

Shortcuts can be customized in **Settings → Keyboard Shortcuts**, with automatic conflict detection and one-click reset to defaults.

---

## 5. Quality Assurance & Validation

Toucan checks your work as you type for the following issues:

- **Placeholder Protection:** Detects mismatches in interpolation variables, including `{{var}}`, `{0}`, `%s`, `:param`, and ICU syntax.
- **Missing & Empty Translations:** Flags untranslated keys, intentional empty strings, or untranslated copies (where target equals source text).
- **Whitespace:** Catches spaces at the start or end that differ from the source. HTML/XML tags and line breaks inside a text are not checked yet.
- **Spell Checking:** Powered by the offline Hunspell engine. Turn it on and import dictionaries per project in **Project Properties → Spelling**. Misspelled words receive squiggly underlines with right-click suggestions.
- **Issues Panel:** Displays all project findings in one place. Double-clicking any issue immediately jumps to and focuses the offending segment.

Approvals track what was reviewed. If the source text or a translation changes after you approve it, the approval is withdrawn and the row shows a **Needs review** marker until you approve it again. This also applies to files changed outside Toucan. Quick filters › **Needs review** lists these; **Not approved** lists every translated value without an approval. The Issues panel shows the count.

To send translations back, turn on multi-select, select keys and choose **Reject…**: their approvals are withdrawn and they show Needs review. **Approve with comment…** approves with a note. Both comments go into the review history, which is saved to `.toucan/review-history.jsonl` with the project and shown in the inspector with the time and local user name.

Validation findings never block you from saving drafts, but strict policies (such as "Require valid translations to approve") can be enabled in **Project Properties → Saving**. With "Require valid translations to approve" on, a push to a content source also leaves out values with validation errors; for services that store whole files, such as Crowdin, the whole file waits until its saved values are valid.

---

## 6. Pre-Translation & Machine Translation

Pre-translate single keys, entire namespaces, or all project languages using Google Translate, DeepL, Microsoft Translator, or AI:

1. Select **Tools → Pre-translate…**
2. Choose your target language, scope, and translation provider.
3. **Dry-Run Preview:** Toucan queries the provider and displays a complete side-by-side diff table of suggested translations without modifying your workspace.
4. **Placeholder Safety:** Variables such as `{{name}}`, `{0}` and `%s` are shielded before sending and restored after translation.
5. Click **Apply Preview** to commit the translations into your workspace with full undo support.

API keys are stored securely in your operating system's native encrypted keystore (DPAPI on Windows; on macOS and Linux AES-GCM with its key in the Keychain or Secret Service), never in your project files or version control.

---

## 7. Bulk Operations

Select multiple keys in the tree or translation list to perform batch operations:
- **Bulk Approve / Reject:** Mark hundreds of translations verified at once.
- **Bulk Pre-translate:** Query providers for all selected keys in one pass.
- **Move to Namespace:** Organize translation keys into modules or folders.
- **Search & Replace:** Replace terminology across keys, values, or comments with full regex support.
- **Grouped Bulk Undo:** Every batch operation commits as a single undo step. Pressing <kbd>Ctrl/Cmd+Z</kbd> rolls back the entire batch, restoring all previous values, comments, and review timestamps.

---

## 8. Safe Saving & Recovery

Toucan uses the following saving and recovery mechanisms:
- **Atomic File Replacement:** Files are written to temporary files, flushed, and swapped in atomically. A sudden crash or power outage never leaves a half-written file.
- **Journaled Rollback (`SaveTransaction`):** In multi-file projects, if saving one file fails (e.g. disk full or locked file), all previously written files in that save operation are automatically rolled back.
- **Crash Recovery Drafts:** Unsaved edits are backed up periodically to a recovery directory. If Toucan closes unexpectedly, reopening the project prompts you to restore your unsaved drafts.
- **External Change Detection:** If a teammate or Git pull modifies translation files while Toucan is open, Toucan detects the change and provides an interactive merge dialog to resolve any conflicts without overwriting disk contents.

## Project terminology and message checks

Open the Dictionary panel to maintain preferred and forbidden terms, edit per-language translations and descriptions, or import/export a glossary CSV. Matching terms appear for the selected source string; select a preferred match to append it to a target field. Save, undo and redo work through the normal project history.

Settings → Validation controls rule enable/severity defaults; project overrides take precedence per rule. The glossary and ICU message-syntax checks appear alongside existing rules. Issues can focus the affected field. Findings never prevent a normal draft save.

Issues → Analysis strictness sets a per-project confidence threshold. An AI finding's Re-translate action opens a preview with overwrite enabled; accepting it is explicit and undoable. See [terminology, syntax limits and supported provider behavior](specs/v0.25-terminology-validation.md).

---

## 9. Compare with Another Folder

**Project → Compare with Folder…** opens another copy of the project (a release, a branch, a vendor's translated copy) read-only beside the one you are editing. Nothing is ever written to the compared folder.

- Each card gets a compared side with that folder's text per language, marked as the same, different or missing here.
- **Take** uses one translation; **Take all** takes the whole card. Each is one undoable edit.
- Keys that only the compared folder has are listed on their own.
- **Sync…** lists everything you could take, by language and by kind: missing keys, untranslated values and different text (left out unless you include it). It can also add a language that only the compared folder has.
- Languages with the same code are paired (`en` with `en-US` when that is the only match); change the pairing under **Languages**.

The compared folder and the pairing are kept in `toucan.tproj` and reopen with the project.

---

## 10. Content Sources (sync with a service)

A content source is a place Toucan syncs translations with: a local folder, your own server through the [Toucan source protocol](source-protocol.md), or Crowdin (preview).

1. **Accounts:** **Sources → Accounts** signs in to a service. Tokens and passwords go to the operating system's secret store, never to the project.
2. **Connect:** **Sources → Add Connection** links the open project to a project on the service. **Sources → Open From Service** (also on the Start screen) creates a local folder from a service project and opens it.
3. **Sync:** **Pull**, **Push** and **Sync** in the Sources panel or menu. Every sync shows a plan first: changes coming in, changes going out, and conflicts with your text and theirs side by side. Differences on a first sync are never merged silently.
4. **Command line:** `toucan sources status|pull|push|sync` does the same from a terminal or CI.

Crowdin is a preview connector. Read what it keeps and how long changes take to show in [known limitations](known-limitations.md#online-services) before you rely on it.

---

## 11. Updates, Feedback and Logs

- **Updates:** Toucan checks for a newer release when it starts, at most once a day, and tells you. From rc.2, the Windows installer and portable versions, the macOS app and the Linux tarball can also download an update, verify it and install it when you quit. This happens only when you choose it, or turn on automatic updates in **Settings → About** ([details](install.md#updates)). Use **Cancel** to stop a download, or **Restart and install** once it is verified to reopen the current project. A normal quit installs the update and leaves Toucan closed. The same page sets the channel (Stable, or Preview for release candidates) and turns the check off. After an update, a notice names the version you came from; **Help → Release Notes** opens the notes at any time.
- **Send Feedback:** **Help → Send Feedback** (or *Send feedback* on the Start screen) opens a form for a bug or an idea. It shows the diagnostics it would include, with secrets and your home folder masked, and opens a pre-filled GitHub issue. Nothing is sent until you submit it on GitHub.
- **After a crash:** the next start offers to report it. If a newer release already fixes that crash, Toucan names the release and offers to download it.
- **Logs:** Toucan keeps a log in `Documents/Toucan/logs`, one file a day, a week kept. **Settings → Integration** shows the folder, sets the folder's size limit and turns on *Detailed logging*. Attach a log to a bug report if you are asked.
- **Files Toucan could not read:** when settings, accounts, the translation memory or similar files are damaged, Toucan sets the file aside (`*.corrupt-<time>`), goes on without it, and lists it once after start.

