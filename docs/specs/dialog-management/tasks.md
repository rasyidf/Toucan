---
title: "dialog-management: tasks"
status: in-progress
progress: "3/4 phases"
updated: 2026-12-11
summary: "Stack, identities, service routing and window activation are done and tested; the manual macOS check with Stage Manager and two copies open is left."
---
# Tasks

## Phase 1: the stack
- [x] `DialogLevel`, `IDialogHandle`, `DialogManager` with the queue, identities and withdrawal
- [x] Unit tests: stacking, waiting, notice order, duplicates, withdrawal, type mismatch, out-of-order close
- [x] Check whether Avalonia delivers native menu clicks to a window that has a modal child (macOS): a dialog window keeps focus and the menu shows only Apple and Toucan; message boxes leave the full menu live

## Phase 2: route every dialog
- [x] `WindowDialogHandle`, `OverlayDialogHandle`; the manager is registered in DI as the one window's
- [x] `DialogService`: levels and identities from the design table; pickers use the manager's owner
- [x] `IAsyncMessageService` level parameter; the crash offer, its fix offer and pending plugins pass `Notice`; the error offer stays an alert; `TestHost` fake records levels
- [x] `DesktopHost`: `plugin:{id}` identity, no unowned fallback
- [x] Headless tests on the real paths: a plugin dialog twice opens once; a message box opens above the open dialog and belongs to it; a notice waits, an alert does not

## Phase 3: bring dialogs back
- [x] `MainWindow.Activated` brings the top dialog forward
- [x] Native menu and key bindings raise the dialog instead of running a command (About and Exit excepted)
- [x] Closing or quitting with a dialog open raises it and cancels
- [x] Headless tests: guarded command, a dialog whose window is gone does not block, activation, every shortcut guarded, close waits

## Phase 4: release
- [x] Headless tests on the real `DialogService`: Settings twice, Project Properties twice, Settings again after it closes, crash offer waits behind Project Properties, a prompt from Settings is owned by Settings (activation and blocked commands are covered in phase 3)
- [ ] Manual check on macOS with Stage Manager and two copies open
- [x] CHANGELOG, multi-window design points at the manager
