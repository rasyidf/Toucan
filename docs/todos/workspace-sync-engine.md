---
title: Workspace sync engine tracker
status: in-progress
progress: "1 open task"
updated: 2026-12-12
summary: "Engine, persistence and destination checks are implemented. JSON, i18next, ARB and Java .properties use document saving; YAML and the other rewrite formats move in 1.x."
---
# Workspace sync engine tracker

Design and acceptance criteria: [Workspace sync engine design](../specs/workspace-sync-engine/design.md). Related release sequencing: [future roadmap](future-roadmap.md).

This tracker contains open work only. Remove shipped items, recount `progress`, and update `updated` and `summary`. Record shipped behavior in the changelog and completed-features document. Archive the tracker and design when the scope ships.

## Phase 6: Source lifecycle and migration

- [ ] Migrate the remaining rewrite formats to document reading and writing, each with fidelity fixtures. Done for 1.0: JSON, namespaced JSON and plain i18next folders, Flutter ARB (comments stay in `@key.description`, V1-10) and Java `.properties` (V1-11). YAML is the next candidate and is in the 1.x backlog of the [roadmap](future-roadmap.md#editor-glossary-and-reporting). PO, XLIFF, RESX, Android XML, iOS `.strings`, TOML, Laravel PHP and CSV stay on the full rewrite and are labelled *Rewrites the file* in Project Properties and [formats.md](../formats.md).

Autosave, ambiguous plugin AddKey and destination approval-policy integration are covered by `WorkspaceDestinationTests`. Autosave no longer acknowledges unrelated external changes. See [v0.25 readiness](../specs/v0.25-readiness.md) (archived).
