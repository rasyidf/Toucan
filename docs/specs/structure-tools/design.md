---
title: "structure-tools: design"
status: planned
updated: 2026-12-14
summary: "A StructurePlan of key moves, creates and deletes with conflicts and file effects, built by pure planners in Toucan.Core, previewed in one dialog, applied as one undo step and shared with the CLI."
---
# Design: structure tools

Requirements: [requirements.md](requirements.md). Work order: [tasks.md](tasks.md).

## Overview

```mermaid
flowchart LR
  I[Operation input<br/>dialog or CLI args] --> P[Planner<br/>Toucan.Core, pure]
  W[(Workspace snapshot)] --> P
  P --> S[StructurePlan<br/>changes, conflicts, file effects]
  S --> V{Preview<br/>or --dry-run}
  V -- choices --> R[Resolve conflicts]
  R --> S
  V -- apply --> A[StructureApplier<br/>one undo group]
  A --> W
  A --> M[Rename map<br/>CSV / JSON]
```

Planners only read the workspace. The applier is the only code that changes it. Because of that split, the preview, the CLI `--dry-run` and the tests all see exactly the change that would be made.

## Structure plan

`Toucan.Core/Structure/StructurePlan.cs`:

| Type | Content |
| --- | --- |
| `StructurePlan` | `Operation` (name and input, for the log and the undo label), `Changes`, `Conflicts`, `FileEffects`, `Warnings`, `RenameMap`. |
| `KeyChange` | One of `Create(key, values, metadata)`, `Move(from, to)`, `Copy(from, to)`, `Delete(key)`, `SetValue(key, language, value)` (used by merge). A change covers every language of the key unless it names one. |
| `Conflict` | The destination key, its sources, the values on each side per language, and the chosen `ConflictResolution`: `KeepTarget`, `TakeSource`, `KeepBoth(suffix)` or `Skip`. Resolving a conflict re-plans only the changes it touches. |
| `FileEffect` | A namespace file or package to create or remove at save, per language, from the document destinations and `PackageService`. |
| `Warning` | A reason, without blocking the plan: a key the scanner sees in code that would no longer exist, a language missing on one side of a project merge, a format that drops metadata, or a key pattern in `analysis.json` that no longer matches. |

A plan is immutable. Resolving conflicts returns a new plan. The plan's counts come from the plan itself, never from the input.

## Planners

One static class per area in `Toucan.Core/Structure/`, all `(WorkspaceSnapshot, Input) → StructurePlan`:

- `KeyPlanner`: `Add`, `AddFromScan`, `Merge`, `Split`, `RenamePattern`, `ConvertStyle`.
- `NamespacePlanner`: `Move`, `Merge`, `Split`, `Flatten`, `Nest`, `Add`. Move is the general case: merge is a move of a whole namespace onto an existing one, and flatten and nest are moves with a computed destination.
- `PackagePlanner`: `MoveKeys`, `Merge`, `Split`.
- `ProjectPlanner`: `MergeFrom(otherWorkspace)` (the other side is read by the Compare with Folder reader) and `Extract(selection, targetFolder)`. Merging brings the suppressions of the keys that are added, not the other project's rules. Extracting copies the rules, pack pins and the suppressions of the extracted keys.

Shared rules, in one place (`KeyRules`):

- A valid key follows the project's existing key validation: segments, separator and forbidden characters.
- Destination keys are computed first, then grouped. Two sources landing on the same key, or a source landing on a key that exists and is not itself moving away, make a conflict. Swaps (`a→b`, `b→a`) are not conflicts; the applier moves through temporary names.
- In a file-per-namespace layout, a key's first segment is its file. A move that changes the first segment moves the entry's document destination with `MoveDocumentEntry`. A namespace with no keys left gets a `FileEffect.Remove`.
- The keys inside a moved namespace are matched on whole segments: `a.b` matches `a.b.c` but not `a.bc`.

## Applying

`StructureApplier.Apply(plan)` in Core:

1. Checks that the snapshot revision the plan was built from is still current. If not, it re-plans and asks again; it never applies a stale plan.
2. Opens `IUndoRedoService.BeginGroup()`, captures the structure, applies the changes in order (deletes of temporary names last), records `RecordStructure(before, after)`, then records the document destinations and package membership in the same group.
3. Marks the touched namespaces changed (`MarkStructureChanged`) so save writes them and the content-source sync sees them as pending.
4. Updates `analysis.json` in the same undo group: suppressions and overrides that name an exact key follow a move, are copied by a split and are removed by a delete. Patterns such as `legal.**` are not rewritten; the preview warns when one no longer matches a key.
5. Returns the rename map. The desktop offers *Save rename map…*, and the CLI writes it with `--rename-map <file>`.

Undo restores the captured structure, so it does not need a reverse operation for each kind of change. The existing `RecordStructure` test pattern (apply, undo, compare) covers every planner.

## Desktop

- **One dialog**, `StructurePreviewDialog`, through the `DialogManager`. It shows a summary line ("Moves 214 keys in 3 languages; 6 conflicts"), a virtualized list of changes, the conflicts with a choice each and *Apply this choice to all*, the file effects and the warnings. *Apply* is disabled while a conflict is set to *Ask*.
- **Input dialogs**: *Add Keys…* (list or TSV paste), *Merge Keys…* (survivor and value per language), *Split Key…* (new names and usages), *Rename by Pattern…*, *Move/Merge/Split Namespace…*, *Move to Package…*, *Merge Project…* and *Extract to New Project…*. Each one builds the input and opens the preview.
- **Entry points**: the Explorer context menu (key, namespace, package), the bulk bar when several keys are selected, the Edit and Project menus, and the command palette. The 1.0 *Move to Namespace* command opens the new move with the selected keys.
- Every command checks `CanChangeKeys` and audit mode the same way the 1.0 structure commands do, and says why it is not available.

## CLI

`Toucan.CLI` gets noun-verb commands that call the same planners and applier, without Avalonia:

```text
toucan keys add [folder] --from keys.tsv [--prefix app.] [--dry-run] [--json]
toucan keys merge [folder] --into app.ok app.okay app.confirm [--values survivor|first-non-empty]
toucan namespaces merge [folder] legacy common --conflicts keep-target|take-source|keep-both|skip|ask
toucan project merge [folder] --from ../other-app --dry-run --json
```

`--conflicts ask` is the default; with conflicts left, the command prints them and exits 2. `--json` prints the plan in the same shape the tests snapshot. The CLI saves through the same save path as `toucan set`. These commands follow the [common rules](../toucan-1.1.md#command-line).

## Performance

Planners work on key strings and one dictionary of existing keys, so a plan is O(keys) and does not touch values except where merge compares them. The preview list is virtualized. The 20,000-translation fixture from the performance tests is the benchmark for the 300 ms plan and 1 s apply targets.

## Alternatives considered

- **Extend each 1.0 command separately.** Each command would keep its own collision logic and its own undo, and the CLI would need a copy of each. One plan type makes preview, CLI and tests share one path.
- **Undo by reverse operations.** More precise for very large projects, but every planner would need a correct inverse. Capturing the structure is what 1.0 already does and is fast enough at the supported size.
- **Rewrite source references.** Different languages and frameworks need different parsers, and a wrong rewrite breaks a build. A rename map lets the team's own codemod do it.
