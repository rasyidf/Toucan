---
title: "dialog-management: design"
status: in-progress
updated: 2026-12-11
summary: "A DialogManager per window holds open dialogs with a level and identity, queues notices, focuses a duplicate, and owns every dialog; DialogService, MessageService and DesktopHost open through it; window activation and blocked menu commands raise the top dialog."
---
# Design: dialog-management

## Where dialogs open today

| Path | Opens | Owner |
| --- | --- | --- |
| `DialogService` | 19 `DialogWindow` subclasses with `ShowDialog(Owner)`, and the storage pickers on `Owner.StorageProvider` | `AppWindows.Active`: active window, else last visible, else main |
| `MessageService` (`IAsyncMessageService`) | `ShowMessageAsync`, `ConfirmAsync`, `ChooseAsync` as `FAContentDialog` overlays | `AppWindows.Active`, else no owner |
| `DesktopHost.ShowDialogAsync` | plugin `PluginDialogWindow` | `AppWindows.Active`, else `Show()` unowned |

The startup notices run one after another in `App` once the main window opens: onboarding, pending plugins, the
crash-report offer. The update check runs 3 seconds later. Unsaved-change and external-change questions come from
`LifecycleHandlers` and can arrive at any time, including from the file watcher.

## DialogManager

The stack is a plain class with no Avalonia types in it, so its rules can be unit tested.

```csharp
public enum DialogLevel { Notice, Task, Alert }

public interface IDialogHandle            // one open dialog
{
    void BringForward();
}

public sealed class DialogManager
{
    public IDialogHandle? Top { get; }
    public bool IsOpen { get; }
    public int WaitingCount { get; }
    public Task<T> ShowAsync<T>(DialogLevel level, string? identity, Func<IDialogHandle?, (IDialogHandle Handle, Task<T> Result)> open,
        CancellationToken cancellationToken = default);
    public void BringTopForward();
}
```

- `ShowAsync` decides when to call `open`, and passes it the handle of the dialog to own it (`null` means the window
  itself).
  - **Alert**: opens at once, owned by `Top`.
  - **Task**: opens at once when `Top` is a task dialog or a notice, or nothing is open. When an alert is open, it waits for the
    alert to close.
  - **Notice**: opens once nothing is open, in the order asked.
- The dialog is open until the `Result` that `open` returned completes; no separate close signal is needed. Its outcome
  (result, error or cancellation) is passed on after the manager lets go of it, so a caller that opens the next dialog
  straight away sees an up-to-date stack.
- An alert or a task dialog that can open does so at once, even when notices are waiting. A notice that could open
  still waits behind waiting requests, so notices keep their order.
- When a dialog closes, waiting requests open while one can: the highest level first, and in the order asked within a
  level. A dialog the user asked for therefore opens before a notice that has waited longer.
- Dialogs can close out of order (an owner before the dialog it owns); each is removed wherever it is in the stack.
- `open` throwing, or its `Result` failing, releases the identity and lets the next waiting request open.
- Identity:
  - A request whose identity is open or waiting gets the same `Task<T>` and calls `BringTopForward()`. It does not call
    `open`.
  - An identity is registered with its result type. Asking for it with a different type is a programming error and
    throws.
- A waiting request takes a `CancellationToken`, so a notice the app no longer needs can be withdrawn. Withdrawing
  completes it with the type's default (`null` or `false`), which every caller already treats as dismissed.
- Everything runs on the UI thread. A call from another thread is marshalled first, as `MessageService.ShowAsync` does
  today.

## Owners and handles

- `WindowDialogHandle` wraps a `DialogWindow`:
  - `BringForward` sets `WindowState` back to `Normal` if needed and calls `Activate()`.
  - The `Result` is the `ShowDialog` task, which completes when the window closes.
- `OverlayDialogHandle` wraps an `FAContentDialog`:
  - `BringForward` activates the window that hosts the overlay.
  - The `Result` is the `ShowAsync` task.
- A dialog's owner is the owner handle's window, else the window the manager belongs to (`WindowDialogs.WindowOf`),
  else the main window. `AppWindows.Active` is only the last resort, at startup before the main window records its
  manager. It is kept for code that only reads the active window, until multi-window replaces it.
- `DialogService` keeps its public interface. Each method maps to a level and an identity:

| Method | Level | Identity |
| --- | --- | --- |
| `ShowOptionsAsync`, `ShowProjectPropertiesAsync`, `ShowManageLanguagesAsync`, `ShowProviderSettingsAsync`, `ShowAccountsAsync`, `ShowStatisticsAsync`, `ShowFeedbackAsync`, `ShowPromptEditorAsync`, `ShowNewProjectAsync`, `ShowImportProjectAsync`, `ShowOpenFromServiceAsync`, `ShowAddConnectionAsync`, `ShowPreTranslateAsync` | Task | method name |
| `ShowSyncPlanAsync`, `ShowCompareSyncAsync`, `ShowSpreadsheetPreviewAsync`, `ShowMigrationReportAsync` | Task | none: each shows a different plan |
| `ShowPromptAsync`, `ShowSecretPromptAsync`, `ShowPickAsync`, `ShowLanguagePromptAsync` | Task | none |
| `ShowOnboardingAsync` | Notice | `onboarding` |
| Pickers | none: they use the stack's owner but are not stacked, since the OS sheet is modal on its own | none |

- `IAsyncMessageService` methods gain an optional `DialogLevel level = DialogLevel.Alert`. These callers pass `Notice`:
  - the crash-report offer and its fix offer (`OfferCrashReportAsync`);
  - the pending-plugins prompt.
- The error-report offer (`OfferErrorReportAsync`) and its fix offer stay alerts: they answer an error that just
  happened, so they must not wait behind open dialogs. `OfferFixAsync` takes the level from its caller.
- The `TestHost` fake message service records each call's level in `Levels`.
- A method whose dialog maps its result to a view model (`ShowOptionsAsync`, `ShowProjectPropertiesAsync`, …) builds the
  view model inside the manager's `open` callback. A duplicate request then builds nothing and gets the same mapped
  result, not a fresh view model that was never shown.
- `DesktopHost`: plugin dialogs are Task level, with identity `plugin:{dialogId}`. The unowned `Show()` fallback is
  removed: a plugin dialog needs a window like any other dialog. `DesktopHost` takes the app's manager; tests that pass
  none get a manager of their own.

## Bringing dialogs back

- `MainWindow` takes the manager and records it with `WindowDialogs.Attach(window, manager)`. Shortcuts and menu
  items find it from their window, so they need no new parameters, and under multi-window each window finds its own.
- `MainWindow.Activated` calls `BringTopForward()` when the top dialog is a window other than the main window. On macOS
  this also covers the Dock, Cmd+Tab and Stage Manager, which all activate the window. A message box drawn inside the
  main window is already in front; skipping it, and `OverlayDialogHandle` not activating a host that is already active,
  keeps activation from looping.
- A dialog blocks its window only while its own window is still visible (`WindowDialogs.IsBlocked`). An entry whose
  window is gone, because its result never arrived, cannot keep the app from closing.
- What phase 1 found on macOS:
  - While a dialog window is open and in front, the menu bar shows only the Apple and Toucan menus. Raising the main
    window behind it does not change that: the dialog keeps focus, so the window's own items cannot be reached.
  - Message boxes are different. They are overlays inside the main window, which stays the key window and keeps its
    full menu.
  - The menu that did nothing was not reproduced again. Per the 2026-12 review it is treated as done; the check below
    stays as a guard.
- Blocked commands: `DialogGuardCommand` wraps a command. It keeps the inner command's enabled state, and while a
  dialog blocks the window it brings the dialog forward instead of running.
  - Every key binding that `KeybindingService.Refresh` creates is wrapped.
  - Every native menu item is wrapped (`MainMenu.FillNative`), except Exit and About.
  - The window menu on Windows and Linux needs no guard: a modal dialog window disables its owner, and a message box
    covers the window, menu included.
- `MainWindow.OnClosing` with a dialog open brings the dialog forward and cancels the close. Quit (Cmd+Q, the Dock)
  closes the main window, so it goes through the same check. *Quit now* sets the confirmed flag first and skips it.

## Where the stack lives

- For now there is one `DialogManager` for the main window. It is created next to `MainWindow` in `App` and registered as
  a singleton. `DialogService`, `MessageService` and `DesktopHost` take it from DI.
- Under multi-window it moves into `WindowSession`. Every dialog then belongs to its own window's stack, which is that
  spec's requirement 5. No change to callers is needed.

## Tests

- **Unit tests** for `DialogManager` with fake handles:
  - an alert stacks over a task dialog;
  - a task dialog waits behind an alert;
  - a notice waits until the stack is empty, and notices open in order;
  - a duplicate identity returns the same result and brings the dialog forward;
  - a waiting notice can be withdrawn;
  - asking for an identity with a different result type throws;
  - closing out of order (an owner closes before its child) leaves a stack that still works.
- **Headless tests** with real windows:
  - opening Settings twice gives one window;
  - activating the main window activates the open dialog;
  - a menu command while a dialog is open runs nothing and activates the dialog;
  - a crash offer asked for while Project Properties is open waits until it closes.
- The `TestHost` fake dialog service keeps working: dialogs it fakes never reach the stack.
