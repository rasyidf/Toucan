using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.Views.Dialogs;
using Toucan.Core.Models;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// The real <see cref="DialogService"/> with the real Settings and Project Properties dialogs: each opens once however
/// often it is asked for, both callers get the same answer, and a crash offer waits until the dialog is closed.
/// </summary>
public sealed class DialogServiceTests : IDisposable
{
    private readonly TestHost _host = new();
    private readonly DialogManager _dialogs = new();
    private readonly Window _main = new();
    private readonly DialogService _service;

    public DialogServiceTests()
    {
        // Stands in for the main window: the manager's own window owns dialogs that have no other owner.
        WindowDialogs.Attach(_main, _dialogs);
        _main.Show();
        _service = new DialogService(_host.Services, _dialogs);
    }

    public void Dispose()
    {
        _main.Close();
        _host.Dispose();
    }

    private T Single<T>() where T : Window => Assert.Single(_main.OwnedWindows.OfType<T>());

    private static void Close(Window dialog)
    {
        dialog.Close();
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task SettingsAskedForTwiceOpensOnceAndBothCallersGetItsAnswer()
    {
        var fromMenu = _service.ShowOptionsAsync();
        var fromShortcut = _service.ShowOptionsAsync(startPage: 2);

        var settings = Single<OptionsDialog>();
        Close(settings);

        Assert.Null(await fromMenu);
        Assert.Null(await fromShortcut);
        Assert.Empty(_main.OwnedWindows.OfType<OptionsDialog>());
    }

    [AvaloniaFact]
    public async Task ProjectPropertiesAskedForTwiceOpensOnce()
    {
        var settings = new ProjectSettings { ProjectPath = _host.CreateJsonProject("props", ("en", """{"title": "Hello"}""")), Languages = ["en"] };

        var first = _service.ShowProjectPropertiesAsync(settings);
        var second = _service.ShowProjectPropertiesAsync(settings);

        Close(Single<ProjectPropertiesDialog>());
        Assert.Null(await first);
        Assert.Null(await second);
    }

    [AvaloniaFact]
    public async Task SettingsCanBeOpenedAgainAfterItCloses()
    {
        var first = _service.ShowOptionsAsync();
        Close(Single<OptionsDialog>());
        await first;

        _ = _service.ShowOptionsAsync();

        Single<OptionsDialog>();
    }

    [AvaloniaFact]
    public async Task ACrashOfferWaitsUntilProjectPropertiesCloses()
    {
        var settings = new ProjectSettings { ProjectPath = _host.CreateJsonProject("crash", ("en", """{"title": "Hello"}""")), Languages = ["en"] };
        var properties = _service.ShowProjectPropertiesAsync(settings);

        _ = new MessageService(_dialogs).ConfirmAsync("Toucan closed unexpectedly last time.", level: DialogLevel.Notice);

        Assert.Equal(1, _dialogs.WaitingCount);
        Close(Single<ProjectPropertiesDialog>());
        await properties;

        Assert.Equal(0, _dialogs.WaitingCount);
        var offer = Assert.IsType<OverlayDialogHandle>(_dialogs.Top);
        Assert.Same(_main, offer.Window);
    }

    [AvaloniaFact]
    public void APromptOpenedFromSettingsIsOwnedBySettings()
    {
        _ = _service.ShowOptionsAsync();
        var settings = Single<OptionsDialog>();

        _ = _service.ShowPromptAsync("Rename", "New name");

        Assert.Single(settings.OwnedWindows.OfType<PromptDialog>());
    }
}
