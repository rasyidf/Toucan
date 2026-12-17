---
title: "structure-tools: tasks"
status: planned
progress: "0/8 phases; 0/3 phase 0 decisions"
updated: 2026-12-14
summary: "Work order for structure tools in 1.1: decisions, the plan engine, key tools, namespace tools, packages and projects, helpers, the CLI, then docs and checks."
---
# Tasks: structure tools

Requirements: [requirements.md](requirements.md). Design: [design.md](design.md). Roadmap: *Structure tools* under the [future plan](../../todos/future-roadmap.md#future-plan-after-v10).

Starts after 1.0.0 is tagged. The `analysis.json` task needs phase 4 of the [analyzer](../analyzer/tasks.md); nothing else here does ([order](../toucan-1.1.md#work-order)). Each phase leaves the build green, the tests passing and `dotnet format` clean, and adds its operations to the user guide.

## Phase 0: decisions **(you)**
- [ ] Confirm 1.1 as the target, or name operations needed in a 1.0.x (requirements, *Decisions*).
- [ ] Confirm *keep the target* as the default conflict choice.
- [ ] Confirm that structure changes on a project linked to a content source are applied locally, that renames are held when the service cannot rename, or block them in 1.1.

## Phase 1: plan engine (Core)
- [ ] `StructurePlan`, `KeyChange`, `Conflict`, `ConflictResolution`, `FileEffect`, `Warning` and the JSON shape used by `--json` and test snapshots.
- [ ] `KeyRules`: destinations, grouping, conflicts, swaps through temporary names, whole-segment matching, file-per-namespace effects.
- [ ] `StructureApplier`: stale-plan check, one undo group, document destinations and package membership, `MarkStructureChanged`, rename map.
- [ ] Suppressions and exact keys in `analysis.json` follow the change, in the same undo step. Warn about patterns that no longer match.
- [ ] Tests: apply then undo restores translations, metadata, review state and destinations exactly; swaps; stale plan; every conflict choice.
- [ ] Benchmark on the 20,000-translation fixture: plan under 300 ms, apply under 1 s.

## Phase 2: keys
- [ ] Bulk add from a list or a TSV with a language header, with prefix and starting value (R1).
- [ ] Add missing keys from the source scanner (R2).
- [ ] Merge keys with a value per language and a survivor (R3).
- [ ] Split a key, listing scanner usages (R4).
- [ ] Rename by pattern, plain or regex (R5), and convert key style (R6).
- [ ] `StructurePreviewDialog` and the input dialogs for these operations, with keyboard and screen-reader checks.

## Phase 3: namespaces
- [ ] Move a subtree. *Move to Namespace* now uses it and resolves conflicts instead of cancelling (R7).
- [ ] Merge namespaces, including the file effects in a file-per-namespace layout (R8).
- [ ] Split a namespace by selection or pattern (R9).
- [ ] Flatten and nest (R10). Add several namespaces (R11).
- [ ] Tests on each file layout that 1.0 opens: one file per language, `locales/<lang>/<ns>.json`, `<ns>.<lang>.json` and namespace folders.

## Phase 4: packages and projects
- [ ] Move keys between packages (R12), and merge and split packages (R13).
- [ ] Merge another project in through the Compare with Folder reader, listing missing languages (R14).
- [ ] Extract to a new project, then optionally remove from this one as a second step (R15).

## Phase 5: helpers
- [ ] Rename map export (CSV and JSON) from the preview and the CLI.
- [ ] After apply, the scanner warning for keys used in code that no longer exist.
- [ ] Duplicate-value finder: lists keys with the same source value as a starting point for *Merge Keys*. It never merges on its own.

## Phase 6: CLI
- [ ] `toucan keys|namespaces|packages|project <verb>` with `--dry-run`, `--json`, `--conflicts` and `--rename-map`. Exit 2 when conflicts are left with `ask` (R16).
- [ ] CLI tests that snapshot the `--json` plans and apply them to fixture projects.

## Phase 7: docs and checks
- [ ] User guide section *Reorganizing a project*, translator-guide notes on merge and split, and CLI help and docs.
- [ ] CHANGELOG entries, and these spec files marked done with their evidence.
