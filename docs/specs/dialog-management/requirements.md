---
title: "dialog-management: requirements"
status: in-progress
progress: "8/8 requirements met, manual check pending"
updated: 2026-12-11
summary: "Dialogs get a level (alert, task, notice): an alert stacks above what is open, a notice waits until nothing is, a dialog already open is focused instead of opened twice, and an open dialog comes forward with its window."
---
# Requirements: dialog-management

## Context

Toucan has 19 dialog windows and three kinds of message box. Each one opens on its own:

- `DialogService` opens each window with `ShowDialog(Owner)`. `Owner` is the active window, else the last visible one,
  else the main window (`AppWindows.Active`).
- `MessageService` shows FluentAvalonia `FAContentDialog` overlays on the same `AppWindows.Active`.
- `DesktopHost.ShowDialogAsync` opens plugin dialogs the same way, and as a plain unowned window when there is no owner.

Nothing records which dialogs are open. That causes three problems.

- **Duplicates.** Settings can be opened twice, for example once from the menu and once from its shortcut.
- **Interruptions.** A startup notice, such as the crash-report offer or the pending-plugins prompt, opens over a dialog
  that is already open.
- **Lost dialogs.** A modal dialog can end up behind other windows. While it is open its window ignores input, and the
  menu items look enabled but do nothing.
  - This was seen during the 2026-12 visual check, with two copies of the app open and macOS Stage Manager on.
  - The dialog was listed as open but drawn nowhere.
  - It was not reproduced on demand.

## Goals

| | Goal |
| --- | --- |
| Specific | Route every dialog window, message box and plugin dialog through one per-window stack that knows each dialog's level and identity. |
| Measurable | **No duplicates:** 0 duplicate dialog windows when any dialog with an identity is asked for twice, checked by a headless test for each of the 14 identities. **No lost dialogs:** 0 cases where activating the window leaves its open dialog behind it, checked by a headless test. **Notices wait:** 0 notices that open over another dialog, checked by tests for the crash offer, pending plugins and onboarding. **Menu answers:** 0 menu commands that do nothing while a dialog is open; each one raises the dialog instead, checked on macOS by hand. **Nothing breaks:** the full test suite and `dotnet format` stay green. |
| Achievable | The stack is a plain class with fake-handle tests. Dialogs keep their XAML and view models. Only `DialogService`, `MessageService`, `DesktopHost`, `MainMenu`, `KeybindingService` and `MainWindow` change. |
| Relevant | Running two copies of the app is today's stand-in for multi-window, and it is how the lost-dialog bug was seen. This work is also multi-window's requirement 5 (every dialog belongs to its window), done ahead of time. |
| Time-bound | Lands in the project-lifecycle bug bash (`fix/project-lifecycle`), before that branch merges into `release/v1.0`, as its own commit after Compare. |

## Decisions

| Topic | Decision |
| --- | --- |
| Levels | Three levels, highest first. **Alert**: errors, confirmations, unsaved and external changes. **Task**: Settings, Project Properties, Compare sync, every other dialog window, and plugin dialogs. **Notice**: onboarding, the crash-report offer, the pending-plugins prompt and other prompts the app raises on its own. |
| Stacking | An alert always stacks above whatever is open. A task dialog stacks above an open task dialog, as it does today. A notice waits in a queue and opens once no dialog is open. |
| Same dialog twice | A dialog that is already open comes forward and the second request gets its result. Prompts with no identity, such as a text prompt or a confirmation, always open. |
| Hidden dialog | When a window is activated, its top open dialog comes forward with it. A menu item or shortcut that the open dialog blocks brings that dialog forward instead of doing nothing. |
| Owner | A dialog is owned by the top open dialog of its window, else that window. It no longer depends on which window macOS reports as active. |
| Where it lands | In the bug bash, ahead of multi-window. It needs none of multi-window's scopes: the stack belongs to one window and is created next to it. Multi-window has no target release, and the bug happens now, with two copies open. Multi-window then only moves the stack into `WindowSession`. |
| Multi-window | The dialog stack belongs to a window. Under [multi-window](../multi-window/requirements.md), each window has its own stack, and a dialog blocks only its own window. |

## Requirements

1. Every dialog window, message box and plugin dialog opens through one dialog manager, with a level and an optional
   identity.
2. An alert opens above the top open dialog, owned by it.
3. A task dialog opens above the top open dialog when that dialog is a task dialog or a notice, or on the window when
   none is open. A task dialog asked for while an alert is open waits until the alert closes, and then opens before any
   waiting notice.
4. A notice opens only when no dialog is open. Otherwise it waits, and waiting notices open one at a time in the order
   they were asked for. A notice the app no longer needs can be withdrawn before it opens.
5. Asking for a dialog whose identity is already open brings it forward and returns that dialog's result. It does not
   open a second copy.
6. Activating a window, through its title bar, the Dock, Stage Manager, Cmd+Tab or the window menu, brings its top open
   dialog forward.
7. While a dialog is open, a menu item or shortcut on the window it blocks brings that dialog forward. About and Quit
   still run with a dialog open.
8. File and folder pickers use the same owner as dialogs.

## Out of scope

- Non-modal tool windows (the developer component gallery).
- Toasts and the notification history, which already queue on their own.
- A Window menu that lists open dialogs.
- Changing what any single dialog shows.
