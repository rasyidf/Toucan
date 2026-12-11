using System.Web;
using Avalonia.Headless.XUnit;
using Toucan.Avalonia.ViewModels;
using Toucan.Avalonia.Views.Dialogs;
using Toucan.Core.Feedback;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>Help → Send Feedback, the crash prompt after a crashed run, and the report offered with an unexpected error.</summary>
public sealed class FeedbackTests
{
    [AvaloniaFact]
    public async Task OpenOnGitHubOpensThePrefilledIssueAndCloses()
    {
        string? opened = null;
        var vm = new FeedbackViewModel("Core: 1.0.0", "Toucan 1.0.0", setClipboard: _ => Task.CompletedTask, openUrl: u => opened = u);
        var submitted = false;
        vm.Submitted += (_, _) => submitted = true;

        Assert.False(vm.OpenOnGitHubCommand.CanExecute(null));
        vm.Summary = "Export drops plurals";
        vm.Details = "Export to XLIFF";
        await vm.OpenOnGitHubCommand.ExecuteAsync(null);

        Assert.True(submitted);
        var query = HttpUtility.ParseQueryString(new Uri(opened!).Query);
        Assert.Equal("bug_report.yml", query["template"]);
        Assert.Equal("Export drops plurals", query["title"]);
        Assert.Equal("Core: 1.0.0", query["diagnostics"]);
    }

    [AvaloniaFact]
    public async Task UncheckedDiagnosticsStayOutOfTheIssue()
    {
        string? opened = null;
        var vm = new FeedbackViewModel("Core: 1.0.0", "Toucan 1.0.0", openUrl: u => opened = u) { Summary = "Idea", KindIndex = 1, IncludeDiagnostics = false };

        await vm.OpenOnGitHubCommand.ExecuteAsync(null);

        var query = HttpUtility.ParseQueryString(new Uri(opened!).Query);
        Assert.Equal("feature_request.yml", query["template"]);
        Assert.DoesNotContain("Core: 1.0.0", opened, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task LongDiagnosticsGoToTheClipboardAndTheDialogStaysOpen()
    {
        string? clipboard = null;
        var diagnostics = new string('d', 12_000);
        var vm = new FeedbackViewModel(diagnostics, "Toucan 1.0.0", setClipboard: t => { clipboard = t; return Task.CompletedTask; }, openUrl: _ => { }) { Summary = "Crash" };
        var submitted = false;
        vm.Submitted += (_, _) => submitted = true;

        await vm.OpenOnGitHubCommand.ExecuteAsync(null);

        Assert.Equal(diagnostics, clipboard);
        Assert.False(submitted);
        Assert.NotEmpty(vm.StatusText);
    }

    [AvaloniaFact]
    public async Task CopyPutsTheMarkdownReportOnTheClipboard()
    {
        string? clipboard = null;
        var vm = new FeedbackViewModel("diag", "Toucan 1.0.0", setClipboard: t => { clipboard = t; return Task.CompletedTask; }) { Summary = "Title", Details = "Steps" };

        await vm.CopyCommand.ExecuteAsync(null);

        Assert.Equal(new FeedbackReport(FeedbackKind.Bug, "Title", "Steps", "Toucan 1.0.0", "diag").ToMarkdown(), clipboard);
    }

    [AvaloniaFact]
    public void AnErrorReportStartsAsABugTitledWithTheError()
    {
        var vm = new FeedbackViewModel("diag", "v", errorSummary: "InvalidOperationException: boom\n   at Somewhere()");

        Assert.True(vm.IsErrorReport);
        Assert.True(vm.IsBug);
        Assert.Equal("InvalidOperationException: boom", vm.Summary);
    }

    [AvaloniaFact]
    public async Task AfterACrashTheUserIsAskedAndYesOpensTheDialogWithTheCrash()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        host.Messages.ConfirmAnswer = true;

        await vm.OfferCrashReportAsync("2026-12-11T09:00:00+07:00 (AppDomain)\nSystem.InvalidOperationException: boom\n   at X()");

        var feedback = Assert.Single(host.Dialogs.Feedback);
        Assert.True(feedback.IsErrorReport);
        Assert.Equal("Crash: System.InvalidOperationException: boom", feedback.Summary);
        Assert.Contains("System.InvalidOperationException: boom", feedback.Diagnostics, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task NoCrashOrNoMeansNoDialog()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();

        await vm.OfferCrashReportAsync(null);
        Assert.Empty(host.Messages.Confirmations);

        host.Messages.ConfirmAnswer = false;
        await vm.OfferCrashReportAsync("crash");
        Assert.Single(host.Messages.Confirmations);
        Assert.Empty(host.Dialogs.Feedback);
    }

    [AvaloniaFact]
    public async Task AnUnexpectedErrorCanBeReportedWithTheExceptionAttached()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        host.Messages.ConfirmAnswer = true;

        await vm.OfferErrorReportAsync(new InvalidOperationException("boom"));

        Assert.Contains("boom", Assert.Single(host.Messages.Confirmations), StringComparison.Ordinal);
        var feedback = Assert.Single(host.Dialogs.Feedback);
        Assert.Equal("InvalidOperationException: boom", feedback.Summary);
        Assert.Contains("System.InvalidOperationException: boom", feedback.Diagnostics, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task SendFeedbackOpensAnEmptyBugReport()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();

        await vm.SendFeedbackCommand.ExecuteAsync(null);

        var feedback = Assert.Single(host.Dialogs.Feedback);
        Assert.False(feedback.IsErrorReport);
        Assert.Empty(feedback.Summary);
        Assert.StartsWith("Toucan ", feedback.Version, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void TheDialogLoadsAndClosesWhenTheIssueOpens()
    {
        var vm = new FeedbackViewModel("diag", "Toucan 1.0.0", openUrl: _ => { }) { Summary = "Title" };
        var dialog = new FeedbackDialog(vm);
        var closed = false;
        dialog.Closed += (_, _) => closed = true;
        dialog.Show();

        vm.OpenOnGitHubCommand.Execute(null);

        Assert.True(closed);
    }
}
