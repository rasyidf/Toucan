---
title: "structure-tools: requirements"
status: planned
progress: "0/16 requirements met"
updated: 2026-12-14
summary: "Bulk add, merge, split, move and pattern rename for keys, namespaces and packages/projects, with one preview-and-undo engine, conflict choices and CLI parity. Planned for Toucan 1.1."
---
# Requirements: structure tools

## Context

Users asked for tools to reshape a project: add many keys at once, merge and split keys, namespaces and projects, and similar bulk changes. Toucan 1.0 has single-step structure edits, but they are scattered and none of them merges or splits:

- **Keys** (`MainWindowViewModel.Edit.cs`): *New Item* (one dotted key from a prompt), *Rename* (`RenameItemCore` renames one segment and every key below it), *Duplicate*, *Copy as Template*, *Copy Key*, *Delete*. *Paste* takes `lang=value` lines into one key.
- **Bulk** (`MainWindowViewModel.Bulk.cs`, `BulkOperationService`): multi-select, then *Delete*, *Move to Namespace* (changes the prefix and cancels on any collision), *Translate*, *Approve*/*Reject* and *Copy to Language*.
- **Namespaces**: *Rename*, *Delete* (`DeleteNamespaces`), *Hide*/*Unhide*. In file layouts with one file per namespace (`en/common.json`, `common.en.json`), the first key segment is the file. `WorkspaceService.AddDocumentEntry`/`MoveDocumentEntry` choose which document an entry is written to.
- **Packages** (`PackageService`): *Create*, *Remove*, *Rename*. There is no way to move keys between packages.
- **Across projects**: *Compare with Folder* with *Sync from Compared* copies values from another folder. The spreadsheet import adds rows from a file. Nothing merges two Toucan projects or splits one off.
- **CLI** (`Toucan.CLI`): `get`, `set`, `list-keys` and friends. It has no structure commands.
- **Undo**: structure edits record one step through `IUndoRedoService.RecordStructure`. Every structure command checks `CanChangeKeys` (whether the resource format allows changing keys) and refuses in audit mode.

Toucan 1.0 is in feature freeze (rc.1 and later), so this work targets **1.1**. Shared rules and the order of work: [Toucan 1.1 overview](../toucan-1.1.md).

## Goals

| | Goal |
| --- | --- |
| Specific | One engine plans every structure change: bulk add, merge, split, move and pattern rename for keys, namespaces and packages, plus merging another project in and splitting part of a project out. The user sees the plan and its conflicts before anything changes, and the whole change undoes in one step. |
| Measurable | Every operation in [Requirements](#requirements) is available in the desktop app and as a CLI verb with `--dry-run`. On a 20,000-translation project (the 1.0 supported size), any plan shows in under 300 ms and applies in under 1 s. A test applies and then undoes each operation, and the project's translations, metadata and review states come back byte for byte. |
| Achievable | Builds on what exists: `RecordStructure` undo, `BulkOperationService`, the document destinations, `PackageService`, the Compare with Folder reader, the source scanner. No new file formats and no plugin API change are needed for 1.1. |
| Relevant | Users asked for it. Today a reorganization takes many separate renames and moves, and any collision cancels a bulk move. |
| Time-bound | Ships in Toucan 1.1, after 1.0.0. Phase 1 (the engine) can start on `main` once 1.0.0 is tagged. |

## Decisions

| Topic | Decision |
| --- | --- |
| Release | 1.1, not 1.0. The 1.0 feature freeze holds. **(you)** Confirm, or name the operations that must ship in a 1.0.x. |
| One engine | Every operation produces a `StructurePlan` (see [design](design.md#structure-plan)) that the preview dialog, the CLI `--dry-run` and the tests read. Nothing changes the workspace except applying a plan. |
| Conflicts | A destination key that already exists is a *conflict*. The default for values is *keep the target*. The user can choose per conflict or for all: keep the target, take the source, keep both (the source gets a suffix such as `_2`), or skip the key. A bulk move no longer cancels as a whole. **(you)** Confirm *keep the target* as the default. |
| What travels with a key | Values in every language, comments, descriptions, review state, approval history, hidden state, pinned document destinations, and suppressions and exact key names in [`analysis.json`](../analyzer/design.md#configuration). When a merge keeps a value, the metadata comes from the same key. |
| Source code | Toucan does not rewrite source code. Every key operation can export a rename map (`old,new` CSV or JSON) for a codemod. After applying, the source scanner reports usages of keys that no longer exist. |
| Content sources | On a project linked to a content source, a structure change is applied locally and marked pending, as edits are today. A rename is sent as a rename when the service supports it (`RenameKeys`). Otherwise it is held with a notice, as [sync](../content-sources/design.md#73-plans) does now, because delete and create would lose the history at the service. A merge sends the kept value and the deletes. **(you)** Confirm, or block structure changes on linked projects in 1.1. |
| Plugin API | This work adds nothing to the plugin API. Plugin API 1.1 ships with Toucan 1.1 for [analyzers](../analyzer/design.md#version-number). A later `IStructureEditApi` would be in a minor version after that. |

## Requirements

### Keys

1. **Bulk add keys.** *Add Keys…* takes a list with one key per line and optional tab-separated values per language (the header names the languages). It also takes a prefix applied to every line and an optional starting value (empty, copy from the source language, or the key's last segment). Invalid keys, duplicate lines and keys that already exist are listed before anything changes.
2. **Add keys found in source code.** The source scanner's *missing keys* (used in code, not in the project) can be selected and added in one step, with the same preview.
3. **Merge keys.** Two or more selected keys become one surviving key. For each language the user picks which value to keep. The default is the survivor's value, then the first non-empty one. The other keys are deleted, and their old names go into the rename map.
4. **Split a key.** One key is copied to two or more new keys with the same values and metadata, and the original is kept or deleted. When the scanner knows where the key is used, the dialog lists the usages so each one can get its own key.
5. **Rename by pattern.** Find and replace over key names (plain text or regex, case sensitive or not), limited to the selection, a namespace or the project. The preview lists each old and new key and the conflicts.
6. **Convert key style.** Converts the selected keys' segments between camelCase, snake_case, kebab-case and PascalCase. The 1.0 case conversions change values; this changes key names.

### Namespaces

7. **Move a namespace.** A whole subtree moves under another prefix (`a.b` → `c.d.b`) or to the root, with conflicts handled as in [Decisions](#decisions). The current *Move to Namespace* becomes this operation applied to the selected keys.
8. **Merge namespaces.** Merge namespace A into namespace B: every key `A.x` becomes `B.x`. In a file-per-namespace layout, A's file is removed after save and B's file receives the keys.
9. **Split a namespace.** Selected keys or subtrees of namespace A, or keys matching a pattern, move to a new or existing namespace C. In a file-per-namespace layout this creates C's file in every language.
10. **Flatten and nest.** *Flatten* removes one level (`a.b.c` → `a.c`) and *Nest* adds one (`a.c` → `a.group.c`), with the same conflict handling.
11. **Add namespaces.** Several empty namespaces can be added at once. In a file-per-namespace layout they become files in every language at the next save. In other layouts a namespace exists only while it has keys, and the dialog says so.

### Packages and projects

12. **Move keys between packages.** Selected keys or namespaces move to another package of the same project.
13. **Merge and split packages.** *Merge packages* moves every key of package A into package B and removes A. *Split package* moves the selected namespaces into a new package.
14. **Merge another project in.** *Merge Project…* reads another Toucan, BabelEdit or plain resource folder with the Compare with Folder reader and plans adding its keys, languages and metadata to this project, with the same conflict choices. Languages missing on either side are listed. This adds keys; *Sync from Compared* still updates the values of keys both sides have.
15. **Split a project out.** *Extract to New Project…* writes the selected namespaces or packages to a new project folder in the same format, with their languages and metadata. It can then remove them from this project, as a separate step with its own undo.

### Common

16. **Preview, undo and CLI for every operation.**
    - Every operation shows its plan before applying: counts, each change, conflicts with their choices, and the files to create or remove.
    - Applying the plan is one undo step, including document destinations and package membership.
    - Each operation has a CLI verb that takes the same input and conflict policy, prints the plan with `--dry-run` (as text, or as JSON with `--json`), and applies it otherwise:
      - `toucan keys add|merge|split|rename|style`
      - `toucan namespaces move|merge|split|flatten|nest|add`
      - `toucan packages move|merge|split`
      - `toucan project merge|extract`
    - The CLI exits 2 when conflicts remain and the policy is `ask` ([exit codes](../toucan-1.1.md#command-line)).
    - Operations follow `CanChangeKeys` and audit mode as today, and show why when they are not available.

## Not in scope

- Rewriting source code. The rename map and the scanner report are the hand-off.
- Merging two projects' histories or translation memories. The translation memory already learns from saved values.
- Structure edits made by plugins or by content-source adapters (a later plugin API minor).
- Automatic suggestions such as "these keys look like duplicates", except the duplicate-value finder in [tasks](tasks.md#phase-5-helpers), which only lists them.
- Splitting one value into several keys by sentence or plural form.
