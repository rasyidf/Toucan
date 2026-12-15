---
title: "multi-window: design"
status: planned
updated: 2026-12-14
summary: "App-wide service provider plus one DI scope per window; window-owned dialogs and panel state; a window registry that routes opens and focuses an open project; plugins reach the focused window through an active-workspace proxy."
---
# Design: multi-window

## Where state lives today

Every service is a singleton in one provider (`App.ConfigureServices`, `AddToucanCore`, `AddToucanAi`, …), and some UI
state is held in statics. What has to become per window:

| Kind | Today | Per window |
| --- | --- | --- |
| Project and workspace | `WorkspaceService` / `IWorkspaceBackend`, `ITranslationManagementService`, `IProjectLifecycleService`, `LanguageManagementService`, `IAutoSaveService`, `IFileWatcherService`, `IAuditService`, `ICommentPersistenceService`, `IRecoveryDraftService`, `SyncCoordinator`, `SourceCodeService`, the `WorkspaceDocument*` save, route and navigation services | yes |
| Editing | `IUndoRedoService` (desktop `UndoRedoService` and Core `ValueUndoHistory`), `BulkOperationService`, `IBulkActionService`, `ISearchAndReplaceService`, `IBackgroundOperationService` | yes |
| UI | `IDialogService` / `DialogService`, `MessageService`, `IErrorReporter`, `MainWindowServices`, `MainWindowViewModel`, `StatusBarViewModel`, `NotificationHistoryViewModel` | yes |
| Statics | `PanelService.Instance` (28 uses: editor mode, Zen, visible panels, layout file), `StatusBarService.Instance`, `KeybindingService` (bound view model), `App.Dialogs` | become per window |
| Shared | `AppOptions`, preferences, `IRecentProjectService`, `ITranslationMemory`, secrets and secure storage, AI settings and prompts, provider settings and registry, `ISourceAccountStore`, plugin host, policy, catalog and activation, `ICommandRegistry`, `DesktopContributions`, `DictionaryRegistry`, `SpellingService`, the language pack store and its updater (from 1.1), formats, validation rules, `ReleaseFeed`, `VersionHistory`, logging, `INotificationCenter` | stay app-wide |

Stateless services (`IProjectService`, `ITranslationStrategyFactory`, `FormatDetector`, validation pipeline and rules)
stay singletons. Any of them that turns out to hold project state moves to the scope (`GlossaryRule` is the first to
check).

From 1.1 the [analyzer](../analyzer/design.md#input-and-findings) replaces the pipeline. Its engine and rules hold no
project state, because each run gets the project's input, so they stay singletons. The findings, the project's
configuration, its pinned packs and the index for incremental runs belong to the window.

## Service provider

- Project, editing and UI services register as `Scoped`. Core registers its own the same way, so the CLI (which
  resolves from the root provider) keeps one instance per run and needs no change.
- The desktop builds the provider with `ValidateScopes = true` in Debug and in tests, so a singleton that captures a
  scoped service fails at once instead of sharing one window's workspace with every window.
- `WindowSession`: an `IServiceScope`, its `MainWindowViewModel`, `MainWindow` and `NotificationPresenter`. It
  wires the lifecycle's unsaved-change, external-change and UI-dispatcher handlers for its own scope (today done once
  in `App`). Disposing it disposes the scope.
- `TestHost.CreateViewModel()` creates a new scope each call, so tests that model a second window or a restart get
  separate state. `TestHost.Services` remains the root.

## Windows

- `WindowRegistry` (app-wide): the open sessions, the focused one (from `Window.Activated`), `FindByProject(path)`,
  `Open(path?)`, `Focus(session)`. `App` asks it for the first window instead of building one itself.
- Opening goes through one method, `WindowRegistry.OpenProjectAsync(path, from, inThisWindow)`:
  1. A window already has the project: focus it.
  2. `inThisWindow`, or `from` has no project: open it in `from` (today's `OpenProjectAsync`).
  3. Otherwise: create a session and open it there.
  Open, Recent, the Start screen, Finder activation (`IActivatableLifetime`), drag-in and a second launch's path all call
  this. The `IActivatableLifetime` handler takes the focused window as `from`.
- Closing: `MainWindow.Closing` asks its own view model, as today. `ShutdownMode` becomes `OnLastWindowClose`. Quit (Cmd+Q,
  the dock and the app menu) walks the sessions with unsaved changes in z-order and stops at the first cancel.
- Restore: `AppOptions.LastProjectPath` becomes a list of `{ path, bounds }` (the old field is read once and kept for
  older builds).
- macOS: the native menu is per window in Avalonia and follows the active window. Menu commands bind to the window's
  own view model; *New Window* and *Quit* go to the registry. The dock menu lists open windows.

## UI statics

- `PanelService` gets an instance per session; `PanelService.Instance` is replaced by the view model's
  `Panels`, and the XAML bindings that use `{x:Static svc:PanelService.Instance}` bind through the view model. The panel
  layout file stays shared: the last window to change it writes it, and new windows start from it.
- `StatusBarService` and `KeybindingService` move onto the session. `App.Dialogs` (used by the menu) reads the focused
  session's dialog service.
- Dialogs already belong to a window through `DialogManager` ([dialog-management](../dialog-management/design.md)): the
  manager moves into `WindowSession`, and `MainWindow`, `DialogService`, `MessageService` and `DesktopHost` take the
  session's manager. A dialog with no other owner is owned by the window its manager belongs to.

## Plugins

- The 1.0 plugin API stays as it is. `IWorkspaceBackend`, as a plugin's broker sees it, is an
  `ActiveWorkspaceBackend` proxy over `WindowRegistry.Focused`.
- `PluginActivationService` already tracks several workspaces (`OpenWorkspaceIds`, `OpenWorkspaceAsync(id)`); each
  session opens and closes its own id, so `WorkspaceOpened` / `WorkspaceClosed` fire per window.
- A plugin operation captures the backend when it starts (the proxy hands out the session's backend, not itself), so
  focus changes don't move work between projects. `CancelForWorkspaceClose` cancels only that workspace's operations.
- Plugin commands run against the focused window. Panels contributed by plugins are created per window.

## Shared writes

`AppOptions`, the recent list, the translation memory and the panel layout already go through one service each. With
one process, the registry makes sure each is a single instance and raises a change event, so other windows refresh
(recent list, theme, font size, language).

## Risks

- Captive dependencies hidden behind factories (`new Lazy<IProjectLifecycleService>(sp.GetRequiredService…)` in
  `AutoSaveService`) resolve from whichever provider the factory got. Factories have to take the scope's provider.
- Statics read during XAML load (`x:Static PanelService.Instance`) must be changed before the second window exists, or
  both windows share one editor mode.
- The headless test suite shares one process-wide UI session (`DisableTestParallelization`); per-window
  `PanelService` removes the need for `ResetProcessWideState`.
