using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.Views.Dialogs;
using Toucan.Plugins.Desktop;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// The real dialog paths go through the <see cref="DialogManager"/>: a plugin dialog asked for twice opens once, a
/// message box opens above the open dialog and is owned by it, and a notice waits until that dialog closes.
/// </summary>
public sealed class DialogRoutingTests
{
    private const string DialogId = "acme.report";

    /// <summary>
    /// A window shown as the bottom of the stack. Headless tests have no desktop lifetime and so no main window; this
    /// stands in for it as the owner of the first dialog.
    /// </summary>
    private static Window Anchor(DialogManager dialogs)
    {
        var window = new Window();
        window.Show();
        _ = dialogs.ShowAsync(DialogLevel.Task, null, _ => (new WindowDialogHandle(window), new TaskCompletionSource<bool>().Task));
        return window;
    }

    private static DesktopHost Plugins(DialogManager dialogs)
    {
        var contributions = new DesktopContributions();
        contributions.AddDialog("acme", new DialogContribution { Id = DialogId, Title = "Report", CreateContent = (_, _) => new TextBlock { Text = "report" } });
        return new DesktopHost(contributions, null!, dialogs);
    }

    private static Window TopWindow(DialogManager dialogs) => Assert.IsAssignableFrom<IWindowDialogHandle>(dialogs.Top).Window!;

    [AvaloniaFact]
    public async Task APluginDialogAskedForTwiceOpensOnce()
    {
        var dialogs = new DialogManager();
        var anchor = Anchor(dialogs);
        var plugins = Plugins(dialogs);

        var first = plugins.ShowDialogAsync(DialogId);
        var second = plugins.ShowDialogAsync(DialogId);

        Assert.Single(anchor.OwnedWindows.OfType<PluginDialogWindow>());
        TopWindow(dialogs).Close();
        Assert.True(await first);
        Assert.True(await second);
    }

    [AvaloniaFact]
    public void AMessageBoxOpensAboveTheOpenDialogAndBelongsToIt()
    {
        var dialogs = new DialogManager();
        Anchor(dialogs);
        _ = Plugins(dialogs).ShowDialogAsync(DialogId);
        var pluginDialog = TopWindow(dialogs);

        _ = new MessageService(dialogs).ConfirmAsync("Discard the report?");

        Assert.IsType<OverlayDialogHandle>(dialogs.Top);
        Assert.Same(pluginDialog, TopWindow(dialogs));
    }

    [AvaloniaFact]
    public void ANoticeWaitsUntilTheOpenDialogCloses()
    {
        var dialogs = new DialogManager();
        var anchor = Anchor(dialogs);
        _ = Plugins(dialogs).ShowDialogAsync(DialogId);
        var pluginDialog = TopWindow(dialogs);

        _ = new MessageService(dialogs).ConfirmAsync("Toucan closed unexpectedly last time.", level: DialogLevel.Notice);

        Assert.Equal(1, dialogs.WaitingCount);
        pluginDialog.Close();
        // The dialog's result arrives on the next dispatcher pass.
        Dispatcher.UIThread.RunJobs();

        // The anchor is still open, so the notice keeps waiting: it never covers a dialog.
        Assert.Equal(1, dialogs.WaitingCount);
        Assert.Same(anchor, TopWindow(dialogs));
    }

    [AvaloniaFact]
    public void AnAlertDoesNotWaitForTheOpenDialog()
    {
        var dialogs = new DialogManager();
        Anchor(dialogs);
        _ = Plugins(dialogs).ShowDialogAsync(DialogId);

        _ = new MessageService(dialogs).ShowMessageAsync("The report could not be saved.");

        Assert.Equal(0, dialogs.WaitingCount);
        Assert.IsType<OverlayDialogHandle>(dialogs.Top);
    }
}
