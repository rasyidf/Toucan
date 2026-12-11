using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.ViewModels;
using Toucan.Avalonia.Views;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// An open dialog blocks its window: activating the window brings the dialog forward, a shortcut or menu command brings
/// it forward instead of acting behind it, and closing the window waits until the dialog is answered. A dialog whose
/// window is already gone never blocks.
/// </summary>
public sealed class DialogBlockingTests
{
    /// <summary>A dialog the test shows as its own window and counts how often it is brought forward.</summary>
    private sealed class FakeDialogWindow : IWindowDialogHandle
    {
        private readonly TaskCompletionSource<bool> _closed = new();
        public Window? Window { get; } = new();
        public int BroughtForward { get; private set; }
        public Task<bool> Result => _closed.Task;
        public void BringForward() => BroughtForward++;

        public void Close()
        {
            Window!.Close();
            _closed.SetResult(true);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static FakeDialogWindow Open(DialogManager dialogs)
    {
        var dialog = new FakeDialogWindow();
        dialog.Window!.Show();
        _ = dialogs.ShowAsync(DialogLevel.Task, null, _ => (dialog, dialog.Result));
        return dialog;
    }

    private sealed class CountingCommand : System.Windows.Input.ICommand
    {
        public int Runs { get; private set; }
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => Runs++;
    }

    [AvaloniaFact]
    public void ACommandBringsTheOpenDialogForwardInsteadOfRunning()
    {
        var dialogs = new DialogManager();
        var window = new Window();
        WindowDialogs.Attach(window, dialogs);
        var inner = new CountingCommand();
        var command = new DialogGuardCommand(window, inner);
        var dialog = Open(dialogs);

        command.Execute(null);

        Assert.Equal(0, inner.Runs);
        Assert.Equal(1, dialog.BroughtForward);

        dialog.Close();
        command.Execute(null);
        Assert.Equal(1, inner.Runs);
    }

    [AvaloniaFact]
    public void ADialogWhoseWindowIsGoneDoesNotBlock()
    {
        var dialogs = new DialogManager();
        var window = new Window();
        WindowDialogs.Attach(window, dialogs);
        var inner = new CountingCommand();
        var dialog = Open(dialogs);

        // The window went away but its result never arrived: the manager still lists it, and it must not block.
        dialog.Window!.Close();
        new DialogGuardCommand(window, inner).Execute(null);

        Assert.Equal(1, inner.Runs);
        Assert.Equal(0, dialog.BroughtForward);
    }

    [AvaloniaFact]
    public void AWindowWithoutAManagerIsNeverBlocked()
    {
        var inner = new CountingCommand();
        new DialogGuardCommand(new Window(), inner).Execute(null);
        Assert.Equal(1, inner.Runs);
    }

    [AvaloniaFact]
    public void ActivatingTheMainWindowBringsItsDialogForward()
    {
        using var host = new TestHost();
        var dialogs = new DialogManager();
        var window = new MainWindow(host.CreateViewModel(), host.Services.GetRequiredService<StatusBarViewModel>(), dialogs);
        var dialog = Open(dialogs);
        var before = dialog.BroughtForward;

        // Headless windows do not trade focus, but showing a window activates it, as coming back to the app does. The
        // Activated event arrives on the next dispatcher pass.
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(dialog.BroughtForward > before);
        dialog.Close();
        window.Close();
    }

    [AvaloniaFact]
    public void EveryShortcutOnTheMainWindowIsGuarded()
    {
        using var host = new TestHost();
        var window = new MainWindow(host.CreateViewModel(), host.Services.GetRequiredService<StatusBarViewModel>());
        window.Show();

        Assert.NotEmpty(window.KeyBindings);
        Assert.All(window.KeyBindings, binding => Assert.IsType<DialogGuardCommand>(binding.Command));
        window.Close();
    }

    [AvaloniaFact]
    public void ClosingTheMainWindowWaitsForTheOpenDialog()
    {
        using var host = new TestHost();
        var dialogs = new DialogManager();
        var window = new MainWindow(host.CreateViewModel(), host.Services.GetRequiredService<StatusBarViewModel>(), dialogs);
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        var dialog = Open(dialogs);
        var before = dialog.BroughtForward;

        window.Close();
        Dispatcher.UIThread.RunJobs();

        Assert.False(closed);
        Assert.True(dialog.BroughtForward > before);

        dialog.Close();
        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True(closed);
    }
}
