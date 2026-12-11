using Avalonia.Controls;

namespace Toucan.Avalonia.Services;

/// <summary>A dialog handle that lives in a window, which is the owner of any dialog opened above it.</summary>
internal interface IWindowDialogHandle : IDialogHandle
{
    /// <summary>The window to own dialogs opened above this one; null when there is none.</summary>
    Window? Window { get; }
}

/// <summary>A dialog that is its own window.</summary>
internal sealed class WindowDialogHandle(Window window) : IWindowDialogHandle
{
    public Window? Window => window;

    public void BringForward()
    {
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }
}

/// <summary>A message box drawn as an overlay inside its host window.</summary>
internal sealed class OverlayDialogHandle(Window? host) : IWindowDialogHandle
{
    // An overlay is not a window: a dialog opened above it belongs to the same host. With no host there is nothing to
    // bring forward, and the next dialog falls back to the main window.
    public Window? Window => host;

    public void BringForward()
    {
        // Activating the host raises its Activated event, which brings the top dialog forward: skip when it is in front.
        if (host is { IsActive: false }) host.Activate();
    }
}

/// <summary>Turns a <see cref="DialogManager"/> owner handle into the window that owns the next dialog.</summary>
internal static class DialogOwner
{
    /// <summary>
    /// The owner's window; with no owner, the window the manager belongs to; else the main window, else whatever
    /// window is active (startup, before the main window records its manager).
    /// </summary>
    public static Window? WindowFor(IDialogHandle? owner, DialogManager dialogs) =>
        (owner as IWindowDialogHandle)?.Window ?? WindowDialogs.WindowOf(dialogs) ?? AppWindows.Main ?? AppWindows.Active;

    /// <summary>Like <see cref="WindowFor"/>, for dialogs that cannot open without an owner.</summary>
    public static Window RequireWindowFor(IDialogHandle? owner, DialogManager dialogs) =>
        WindowFor(owner, dialogs) ?? throw new InvalidOperationException("No window is open to own the dialog.");
}

/// <summary>Which <see cref="DialogManager"/> belongs to a window, so menus and shortcuts can find it from the window alone.</summary>
internal static class WindowDialogs
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, DialogManager> s_managers = new();

    /// <summary>Records the manager whose dialogs block <paramref name="window"/>.</summary>
    public static void Attach(Window window, DialogManager dialogs) => s_managers.AddOrUpdate(window, dialogs);

    /// <summary>The window's manager, or null when it has none.</summary>
    public static DialogManager? Of(Window window) => s_managers.TryGetValue(window, out var dialogs) ? dialogs : null;

    /// <summary>The open window that <paramref name="dialogs"/> belongs to, or null when none has recorded it.</summary>
    public static Window? WindowOf(DialogManager dialogs)
    {
        foreach (var (window, manager) in s_managers)
            if (ReferenceEquals(manager, dialogs) && window.IsVisible) return window;
        return null;
    }

    /// <summary>
    /// Whether a dialog that is still on screen blocks the window. A dialog whose window is already gone never blocks,
    /// so an entry that was not cleaned up cannot keep the app from closing.
    /// </summary>
    public static bool IsBlocked(Window window) => Of(window)?.Top is IWindowDialogHandle { Window.IsVisible: true };

    /// <summary>When a dialog blocks the window, brings it forward and returns true.</summary>
    public static bool RaiseIfBlocked(Window window)
    {
        if (!IsBlocked(window)) return false;
        Of(window)!.BringTopForward();
        return true;
    }
}

/// <summary>
/// A window command that, while a dialog blocks the window, brings the dialog forward instead of running. It keeps the
/// inner command's enabled state, so menu items look the same and answer with the dialog that needs attention.
/// </summary>
internal sealed class DialogGuardCommand(Window window, System.Windows.Input.ICommand inner) : System.Windows.Input.ICommand
{
    /// <summary>The command this one runs when no dialog is in the way.</summary>
    public System.Windows.Input.ICommand Inner => inner;

    public event EventHandler? CanExecuteChanged
    {
        add => inner.CanExecuteChanged += value;
        remove => inner.CanExecuteChanged -= value;
    }

    public bool CanExecute(object? parameter) => inner.CanExecute(parameter);

    public void Execute(object? parameter)
    {
        if (WindowDialogs.RaiseIfBlocked(window)) return;
        inner.Execute(parameter);
    }
}
