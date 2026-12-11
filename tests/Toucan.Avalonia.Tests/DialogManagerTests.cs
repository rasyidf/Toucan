using Toucan.Avalonia.Services;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// The rules of <see cref="DialogManager"/>: alerts open above anything, task dialogs above task dialogs and notices,
/// notices only when nothing is open and in the order asked; a dialog that is already open comes forward instead of
/// opening twice; a waiting notice can be withdrawn.
/// </summary>
public sealed class DialogManagerTests
{
    /// <summary>A dialog the tests open and close by hand.</summary>
    private sealed class FakeDialog(string name, IDialogHandle? owner) : IDialogHandle
    {
        private readonly TaskCompletionSource<string?> _closed = new();
        public string Name { get; } = name;
        public IDialogHandle? Owner { get; } = owner;
        public int BroughtForward { get; private set; }
        public Task<string?> Result => _closed.Task;
        public void BringForward() => BroughtForward++;
        public void Close(string? result = null) => _closed.SetResult(result);
    }

    private readonly DialogManager _dialogs = new();
    private readonly Dictionary<string, FakeDialog> _shown = [];
    private readonly List<string> _order = [];

    private Task<string?> Show(string name, DialogLevel level, string? identity = null, CancellationToken cancellationToken = default) =>
        _dialogs.ShowAsync(level, identity, owner =>
        {
            var dialog = new FakeDialog(name, owner);
            _shown[name] = dialog;
            _order.Add(name);
            return (dialog, dialog.Result);
        }, cancellationToken);

    [Fact]
    public void ADialogOpensAtOnceWhenNothingIsOpen()
    {
        foreach (var level in Enum.GetValues<DialogLevel>())
        {
            var dialogs = new DialogManager();
            var opened = false;
            _ = dialogs.ShowAsync(level, null, _ => { opened = true; return (new FakeDialog("x", null), Task.FromResult<string?>(null)); });
            Assert.True(opened, $"{level} should open when nothing is open");
        }
    }

    [Fact]
    public void AnAlertStacksAboveATaskDialogAndIsOwnedByIt()
    {
        _ = Show("settings", DialogLevel.Task);
        _ = Show("error", DialogLevel.Alert);

        Assert.Same(_shown["settings"], _shown["error"].Owner);
        Assert.Same(_shown["error"], _dialogs.Top);
    }

    [Fact]
    public void ATaskDialogStacksAboveATaskDialog()
    {
        _ = Show("properties", DialogLevel.Task);
        _ = Show("prompt", DialogLevel.Task);

        Assert.Equal(["properties", "prompt"], _order);
        Assert.Same(_shown["properties"], _shown["prompt"].Owner);
    }

    [Fact]
    public void ATaskDialogStacksAboveANotice()
    {
        _ = Show("onboarding", DialogLevel.Notice);
        _ = Show("settings", DialogLevel.Task);

        Assert.Same(_shown["onboarding"], _shown["settings"].Owner);
    }

    [Fact]
    public async Task ATaskDialogWaitsBehindAnAlert()
    {
        _ = Show("unsaved", DialogLevel.Alert);
        var settings = Show("settings", DialogLevel.Task);

        Assert.DoesNotContain("settings", _order);
        Assert.Equal(1, _dialogs.WaitingCount);

        _shown["unsaved"].Close();
        Assert.Contains("settings", _order);
        Assert.Null(_shown["settings"].Owner);

        _shown["settings"].Close("saved");
        Assert.Equal("saved", await settings);
    }

    [Fact]
    public void ANoticeWaitsUntilNothingIsOpen()
    {
        _ = Show("properties", DialogLevel.Task);
        _ = Show("prompt", DialogLevel.Task);
        _ = Show("crash", DialogLevel.Notice);

        Assert.DoesNotContain("crash", _order);
        _shown["prompt"].Close();
        Assert.DoesNotContain("crash", _order);
        _shown["properties"].Close();

        Assert.Contains("crash", _order);
        Assert.Null(_shown["crash"].Owner);
    }

    [Fact]
    public void ANoticeDoesNotCoverAnotherNotice()
    {
        _ = Show("onboarding", DialogLevel.Notice);
        _ = Show("crash", DialogLevel.Notice);

        Assert.Equal(["onboarding"], _order);
        _shown["onboarding"].Close();
        Assert.Equal(["onboarding", "crash"], _order);
    }

    [Fact]
    public void NoticesOpenOneAtATimeInTheOrderAsked()
    {
        _ = Show("settings", DialogLevel.Task);
        _ = Show("crash", DialogLevel.Notice);
        _ = Show("plugins", DialogLevel.Notice);
        _ = Show("whats-new", DialogLevel.Notice);

        _shown["settings"].Close();
        Assert.Equal(["settings", "crash"], _order);
        _shown["crash"].Close();
        Assert.Equal(["settings", "crash", "plugins"], _order);
        _shown["plugins"].Close();
        Assert.Equal(["settings", "crash", "plugins", "whats-new"], _order);
    }

    [Fact]
    public void AnAlertDoesNotWaitBehindWaitingNotices()
    {
        _ = Show("settings", DialogLevel.Task);
        _ = Show("crash", DialogLevel.Notice);
        _ = Show("error", DialogLevel.Alert);

        Assert.Equal(["settings", "error"], _order);
    }

    [Fact]
    public void ATaskDialogWaitingBehindAnAlertGoesBeforeAnEarlierNotice()
    {
        _ = Show("unsaved", DialogLevel.Alert);
        _ = Show("crash", DialogLevel.Notice);
        _ = Show("settings", DialogLevel.Task);

        _shown["unsaved"].Close();

        // The notice was asked for first, but the user asked for Settings: Settings opens and the notice keeps waiting.
        Assert.Equal(["unsaved", "settings"], _order);
        Assert.Equal(1, _dialogs.WaitingCount);
        _shown["settings"].Close();
        Assert.Equal(["unsaved", "settings", "crash"], _order);
    }

    [Fact]
    public async Task AskingForAnOpenDialogBringsItForwardAndSharesItsResult()
    {
        var first = Show("settings", DialogLevel.Task, identity: "options");
        var second = Show("settings-again", DialogLevel.Task, identity: "options");

        Assert.Equal(["settings"], _order);
        Assert.Equal(1, _shown["settings"].BroughtForward);
        Assert.Same(first, second);

        _shown["settings"].Close("ok");
        Assert.Equal("ok", await second);
    }

    [Fact]
    public void AskingForAnOpenDialogBringsTheTopDialogForward()
    {
        _ = Show("settings", DialogLevel.Task, identity: "options");
        _ = Show("prompt", DialogLevel.Task);

        _ = Show("settings-again", DialogLevel.Task, identity: "options");

        // The prompt is owned by Settings and blocks it, so the prompt is what must be seen.
        Assert.Equal(1, _shown["prompt"].BroughtForward);
        Assert.Equal(0, _shown["settings"].BroughtForward);
    }

    [Fact]
    public void AskingForAWaitingDialogDoesNotQueueItTwice()
    {
        _ = Show("unsaved", DialogLevel.Alert);
        var first = Show("crash", DialogLevel.Notice, identity: "crash");
        var second = Show("crash-again", DialogLevel.Notice, identity: "crash");

        Assert.Same(first, second);
        Assert.Equal(1, _dialogs.WaitingCount);
    }

    [Fact]
    public void AClosedDialogCanBeOpenedAgain()
    {
        _ = Show("settings", DialogLevel.Task, identity: "options");
        _shown["settings"].Close();

        _ = Show("settings-again", DialogLevel.Task, identity: "options");

        Assert.Equal(["settings", "settings-again"], _order);
    }

    [Fact]
    public void AskingForAnIdentityWithAnotherResultTypeThrows()
    {
        _ = Show("settings", DialogLevel.Task, identity: "options");

        // Thrown at once, not through the task: it is a programming error, not a dialog outcome.
        Assert.Throws<InvalidOperationException>(() =>
        {
            _ = _dialogs.ShowAsync<bool>(DialogLevel.Task, "options", _ => (new FakeDialog("x", null), Task.FromResult(true)));
        });
    }

    [Fact]
    public async Task AWaitingNoticeCanBeWithdrawn()
    {
        using var cancel = new CancellationTokenSource();
        _ = Show("settings", DialogLevel.Task);
        var crash = Show("crash", DialogLevel.Notice, identity: "crash", cancellationToken: cancel.Token);

        await cancel.CancelAsync();

        Assert.Null(await crash);
        Assert.Equal(0, _dialogs.WaitingCount);
        _shown["settings"].Close();
        Assert.Equal(["settings"], _order);

        // Withdrawn, so the identity is free again.
        _ = Show("crash-again", DialogLevel.Notice, identity: "crash");
        Assert.Equal(["settings", "crash-again"], _order);
    }

    [Fact]
    public async Task WithdrawingAnOpenDialogDoesNothing()
    {
        using var cancel = new CancellationTokenSource();
        var crash = Show("crash", DialogLevel.Notice, cancellationToken: cancel.Token);

        await cancel.CancelAsync();

        Assert.False(crash.IsCompleted);
        _shown["crash"].Close("report");
        Assert.Equal("report", await crash);
    }

    [Fact]
    public void DialogsThatCloseOutOfOrderLeaveTheStackWorking()
    {
        _ = Show("properties", DialogLevel.Task);
        _ = Show("prompt", DialogLevel.Task);
        _ = Show("crash", DialogLevel.Notice);

        // The owner goes first, then the dialog it owned.
        _shown["properties"].Close();
        Assert.Same(_shown["prompt"], _dialogs.Top);
        Assert.DoesNotContain("crash", _order);

        _shown["prompt"].Close();
        Assert.Same(_shown["crash"], _dialogs.Top);
    }

    [Fact]
    public async Task ADialogThatFailsToOpenReleasesItsIdentityAndTheQueue()
    {
        var failed = _dialogs.ShowAsync<string?>(DialogLevel.Task, "options", _ => throw new InvalidOperationException("no window"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => failed);
        Assert.False(_dialogs.IsOpen);
        _ = Show("settings", DialogLevel.Task, identity: "options");
        Assert.Equal(["settings"], _order);
    }

    [Fact]
    public async Task ADialogThatFailsWhileOpenPassesTheErrorOnAndLetsTheNextOneOpen()
    {
        var broken = new TaskCompletionSource<string?>();
        var shown = _dialogs.ShowAsync(DialogLevel.Task, null, _ => (new FakeDialog("broken", null), broken.Task));
        _ = Show("crash", DialogLevel.Notice);

        broken.SetException(new InvalidOperationException("render failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => shown);
        Assert.Contains("crash", _order);
    }

    [Fact]
    public void ADialogThatClosesAtOnceLetsTheNextOneOpen()
    {
        _ = Show("unsaved", DialogLevel.Alert);
        _ = _dialogs.ShowAsync(DialogLevel.Task, null, _ => (new FakeDialog("instant", null), Task.FromResult<string?>(null)));
        _ = Show("settings", DialogLevel.Task);

        _shown["unsaved"].Close();

        Assert.Contains("settings", _order);
        Assert.Same(_shown["settings"], _dialogs.Top);
    }

    [Fact]
    public void BringTopForwardRaisesOnlyTheTopDialog()
    {
        _ = Show("properties", DialogLevel.Task);
        _ = Show("prompt", DialogLevel.Task);

        _dialogs.BringTopForward();

        Assert.Equal(1, _shown["prompt"].BroughtForward);
        Assert.Equal(0, _shown["properties"].BroughtForward);
    }

    [Fact]
    public void BringTopForwardWithNothingOpenDoesNothing()
    {
        _dialogs.BringTopForward();
        Assert.Null(_dialogs.Top);
        Assert.False(_dialogs.IsOpen);
    }
}
