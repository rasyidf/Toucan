---
title: "multi-window: tasks"
status: planned
progress: "0/6 phases"
updated: 2026-12-11
summary: "Six phases from per-window DI scopes to plugin routing through the focused window. Not started; planned after 1.0."
---
# Tasks

## Phase 1: scopes without a second window
- [ ] Register project, editing and UI services as scoped (Core and desktop); fix factories to use the scope's provider
- [ ] `ValidateScopes` in Debug and tests; fix every captive dependency it finds
- [ ] `WindowSession`; `App` creates the first window through it; lifecycle handlers per session
- [ ] `TestHost.CreateViewModel()` creates a scope; full suite green

## Phase 2: UI statics
- [ ] `PanelService` per session; XAML bindings through the view model
- [ ] `StatusBarService`, `KeybindingService`, `App.Dialogs` per session
- [ ] Move the `DialogManager` ([dialog-management](../dialog-management/design.md)) into `WindowSession`

## Phase 3: windows
- [ ] `WindowRegistry` with focus tracking and `OpenProjectAsync(path, from, inThisWindow)`
- [ ] File → New Window, Open in This Window; Open, Recent, Start screen, Finder, drag-in and second launch go through the registry
- [ ] Same project focuses its window
- [ ] `OnLastWindowClose`; quit asks each dirty window in turn

## Phase 4: plugins
- [ ] `ActiveWorkspaceBackend` proxy; operations keep the backend they started with
- [ ] Workspace open and close per session; cancel only that workspace's work
- [ ] Plugin panels per window

## Phase 5: restore and shared state
- [ ] Reopen every window and its bounds on start; read the old `LastProjectPath` once
- [ ] Change events for settings, recent list and translation memory

## Phase 6: release
- [ ] Tests: two windows edit, undo and save apart; same project focuses; quit with two dirty windows; plugin sees the focused window
- [ ] id-ID strings, CHANGELOG, docs
- [ ] Manual check on macOS, Windows and Linux
