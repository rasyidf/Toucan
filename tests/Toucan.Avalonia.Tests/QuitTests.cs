using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.ViewModels;
using Toucan.Avalonia.Views;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Services;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// The app can always be quit: a close that is stuck, an error while closing, and errors that keep coming all offer
/// "Quit now", which keeps unsaved edits as a recovery draft.
/// </summary>
public sealed class QuitTests
{
    private const string En = "{\"app\":{\"title\":\"Hello\"}}";
    private const string Fr = "{\"app\":{\"title\":\"Bonjour\"}}";

    /// <summary>
    /// An open project with an unsaved edit, whose unsaved-changes prompt gets no answer until the test gives one
    /// (it must, or the stuck close keeps the project lock and disposing the host waits forever).
    /// </summary>
    private static async Task<(TestHost Host, MainWindowViewModel Vm, string Folder, TaskCompletionSource<UnsavedChangesChoice> Answer)> StuckCloseAsync()
    {
        var host = new TestHost();
        var folder = host.CreateJsonProject("quit", ("en", En), ("fr", Fr));
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(folder);
        vm.PagingController.Data.Single(g => g.Namespace == "app.title").Translations.Single(t => t.Language == "en").Value = "Unsaved";
        vm.FlushPendingEdits();
        var answer = new TaskCompletionSource<UnsavedChangesChoice>();
        Lifecycle(host).SetUnsavedChangesHandler(new AnswersLater(answer.Task));
        return (host, vm, folder, answer);
    }

    private static ProjectLifecycleService Lifecycle(TestHost host) => (ProjectLifecycleService)host.Services.GetRequiredService<IProjectLifecycleService>();

    [AvaloniaFact]
    public async Task ClosingAgainWhileACloseIsStuckOffersQuitNowAndKeepsTheEditsAsADraft()
    {
        var (host, vm, folder, answer) = await StuckCloseAsync();
        using var _ = host;
        var quit = 0;
        vm.QuitNowRequested += (_, _) => quit++;

        var first = vm.RequestCloseAsync();
        Assert.False(first.IsCompleted);
        Assert.True(vm.IsClosing);

        Assert.True(await vm.RequestCloseAsync());

        Assert.Contains("still trying to close", Assert.Single(host.Messages.Confirmations), StringComparison.Ordinal);
        Assert.Equal(1, quit);
        var draft = host.Services.GetRequiredService<IRecoveryDraftService>().TryRead(folder);
        Assert.Contains(draft!.Entries, e => e.Value == "Unsaved");
        answer.SetResult(UnsavedChangesChoice.Discard);
        await first;
    }

    [AvaloniaFact]
    public async Task KeepOpenLeavesTheStuckCloseAlone()
    {
        var (host, vm, _, answer) = await StuckCloseAsync();
        using var __ = host;
        var quit = false;
        vm.QuitNowRequested += (_, _) => quit = true;
        var first = vm.RequestCloseAsync();
        host.Messages.ConfirmAnswer = false;

        Assert.False(await vm.RequestCloseAsync());

        Assert.False(quit);
        Assert.True(vm.IsClosing);
        // The first close still finishes normally once its prompt is answered.
        answer.SetResult(UnsavedChangesChoice.Discard);
        Assert.True(await first);
        Assert.False(vm.IsClosing);
    }

    [AvaloniaFact]
    public async Task AnErrorWhileClosingOffersQuitNowInsteadOfAReport()
    {
        var (host, vm, _, answer) = await StuckCloseAsync();
        using var __ = host;
        var quit = false;
        vm.QuitNowRequested += (_, _) => quit = true;
        var first = vm.RequestCloseAsync();

        await vm.OnUnexpectedErrorAsync(new InvalidOperationException("broken while closing"));

        var message = Assert.Single(host.Messages.Confirmations);
        Assert.Contains("while closing: broken while closing", message, StringComparison.Ordinal);
        Assert.Empty(host.Dialogs.Feedback);
        Assert.True(quit);
        answer.SetResult(UnsavedChangesChoice.Discard);
        await first;
    }

    [AvaloniaFact]
    public async Task AnErrorThrownByTheCloseItselfOffersQuitNow()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(host.CreateJsonProject("p", ("en", En)));
        host.Services.GetRequiredService<ITranslationManagementService>().NotifyConfigurationChanged(true);
        Lifecycle(host).SetUnsavedChangesHandler(new Throws());
        var quit = false;
        vm.QuitNowRequested += (_, _) => quit = true;

        host.Messages.ConfirmAnswer = false;
        Assert.False(await vm.RequestCloseAsync());
        Assert.False(quit);
        Assert.False(vm.IsClosing);

        host.Messages.ConfirmAnswer = true;
        Assert.True(await vm.RequestCloseAsync());
        Assert.True(quit);
        Assert.All(host.Messages.Confirmations, m => Assert.Contains("could not close the project: boom", m, StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task ErrorsThatKeepComingOfferQuitInsteadOfAReportEachTime()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        var now = DateTimeOffset.Parse("2026-12-11T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        vm.Clock = () => now;
        host.Messages.ConfirmAnswer = false;
        var quit = false;
        vm.QuitNowRequested += (_, _) => quit = true;

        await vm.OnUnexpectedErrorAsync(new InvalidOperationException("one"));
        now = now.AddSeconds(10);
        await vm.OnUnexpectedErrorAsync(new InvalidOperationException("two"));
        Assert.All(host.Messages.Confirmations, m => Assert.StartsWith("Something went wrong:", m, StringComparison.Ordinal));

        now = now.AddSeconds(10);
        host.Messages.ConfirmAnswer = true;
        await vm.OnUnexpectedErrorAsync(new InvalidOperationException("three"));

        Assert.Contains("keeps running into errors. The last one: three", host.Messages.Confirmations[^1], StringComparison.Ordinal);
        Assert.True(quit);
    }

    [AvaloniaFact]
    public async Task ErrorsFarApartAreReportedOneByOne()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        var now = DateTimeOffset.Parse("2026-12-11T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        vm.Clock = () => now;
        host.Messages.ConfirmAnswer = false;

        for (var i = 0; i < 4; i++)
        {
            await vm.OnUnexpectedErrorAsync(new InvalidOperationException($"error {i}"));
            now = now.AddSeconds(20);
        }

        // The first is offered for a report; the same error again is only shown, since the user dismissed it.
        var messages = host.Messages.Confirmations.Concat(host.Messages.Shown).ToList();
        Assert.Equal(4, messages.Count);
        Assert.All(messages, m => Assert.StartsWith("Something went wrong:", m, StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task ErrorsWhileAPromptIsOpenDoNotStackPrompts()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        host.Messages.PendingConfirm = new TaskCompletionSource<bool>();

        var first = vm.OnUnexpectedErrorAsync(new InvalidOperationException("first"));
        await vm.OnUnexpectedErrorAsync(new InvalidOperationException("second"));
        await vm.OnUnexpectedErrorAsync(new InvalidOperationException("third"));
        Assert.Single(host.Messages.Confirmations);

        host.Messages.PendingConfirm.SetResult(false);
        await first;
        host.Messages.PendingConfirm = null;
        host.Messages.ConfirmAnswer = false;
        // The errors behind the open prompt still count: the next one offers to quit.
        await vm.OnUnexpectedErrorAsync(new InvalidOperationException("fourth"));
        Assert.Contains("keeps running into errors", host.Messages.Confirmations[^1], StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task CancellingAnUpdateRestartClearsTheProjectForTheNextQuit()
    {
        var (host, vm, folder, answer) = await StuckCloseAsync();
        using var _ = host;
        var window = new MainWindow(vm, host.Services.GetRequiredService<StatusBarViewModel>());
        window.Show();
        try
        {
            Services.UpdateInstaller.RestartProject = folder;
            answer.SetResult(UnsavedChangesChoice.Cancel);
            window.Close();
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.True(window.IsVisible);
            Assert.Null(Services.UpdateInstaller.RestartProject);
        }
        finally
        {
            Services.UpdateInstaller.RestartProject = null;
            Lifecycle(host).SetUnsavedChangesHandler(new AnswersLater(Task.FromResult(UnsavedChangesChoice.Discard)));
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task TheWindowClosesWhenQuitNowIsChosenOverAStuckClose()
    {
        var (host, vm, _, answer) = await StuckCloseAsync();
        using var __ = host;
        var window = new MainWindow(vm, host.Services.GetRequiredService<StatusBarViewModel>());
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();

        window.Close();
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.False(closed);
        Assert.True(vm.IsClosing);

        window.Close();
        for (var i = 0; i < 20 && !closed; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Assert.True(closed);
        Assert.Contains("still trying to close", Assert.Single(host.Messages.Confirmations), StringComparison.Ordinal);
        answer.SetResult(UnsavedChangesChoice.Discard);
    }

    private sealed class AnswersLater(Task<UnsavedChangesChoice> answer) : IUnsavedChangesHandler
    {
        public Task<UnsavedChangesChoice> PromptAsync() => answer;
    }

    private sealed class Throws : IUnsavedChangesHandler
    {
        public Task<UnsavedChangesChoice> PromptAsync() => throw new InvalidOperationException("boom");
    }
}
