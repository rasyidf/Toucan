using System.Web;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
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

    private const string CrashMarker = "2026-12-11T09:00:00+07:00 (AppDomain)\nSystem.InvalidOperationException: boom\n   at Toucan.Core.Services.ProjectService.Write(String path)";

    [AvaloniaFact]
    public async Task ACrashReportCarriesItsSignatureAndAReportedCrashIsNotAskedAgain()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        host.Messages.ConfirmAnswer = true;

        await vm.OfferCrashReportAsync(CrashMarker);
        var feedback = Assert.Single(host.Dialogs.Feedback);
        Assert.Equal(CrashSignature.Compute(CrashMarker), feedback.Signature);
        Assert.StartsWith($"[{feedback.Signature}] Crash: ", feedback.Report.Title, StringComparison.Ordinal);

        // Copying the report counts as reporting it: the next launch with the same crash stays quiet.
        await feedback.CopyCommand.ExecuteAsync(null);
        await vm.OfferCrashReportAsync(CrashMarker.Replace("boom", "other message", StringComparison.Ordinal));

        Assert.Single(host.Messages.Confirmations);
        Assert.Single(host.Dialogs.Feedback);
    }

    [AvaloniaFact]
    public async Task ADismissedCrashIsNotAskedAgainButAnotherCrashIs()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        host.Messages.ConfirmAnswer = false;

        await vm.OfferCrashReportAsync(CrashMarker);
        await vm.OfferCrashReportAsync(CrashMarker);
        Assert.Single(host.Messages.Confirmations);

        await vm.OfferCrashReportAsync(CrashMarker.Replace("InvalidOperationException", "ArgumentException", StringComparison.Ordinal));
        Assert.Equal(2, host.Messages.Confirmations.Count);
    }

    [AvaloniaFact]
    public async Task AReportedErrorIsShownWithoutTheOfferNextTime()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        host.Messages.ConfirmAnswer = true;
        var error = Thrown();

        await vm.OfferErrorReportAsync(error);
        await Assert.Single(host.Dialogs.Feedback).CopyCommand.ExecuteAsync(null);
        await vm.OfferErrorReportAsync(error);

        Assert.Single(host.Messages.Confirmations);
        Assert.Contains("You already reported this problem.", Assert.Single(host.Messages.Shown), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task AKnownIssueIsOfferedAndOpeningItCopiesTheReport()
    {
        string? clipboard = null, opened = null;
        var issue = new KnownIssue(42, "[crash-abc123] boom", new Uri("https://github.com/rasyidf/Toucan/issues/42"), IsOpen: true);
        string? asked = null;
        var vm = new FeedbackViewModel("diag", "Toucan 1.0.0", "Crash: boom",
            setClipboard: t => { clipboard = t; return Task.CompletedTask; }, openUrl: u => opened = u,
            signature: "crash-abc123", findKnownIssue: (s, _) => { asked = s; return Task.FromResult<KnownIssue?>(issue); });
        bool reported = false, submitted = false;
        vm.Reported += (_, _) => reported = true;
        vm.Submitted += (_, _) => submitted = true;

        await vm.StartKnownIssueCheck(TestContext.Current.CancellationToken);

        Assert.Equal("crash-abc123", asked);
        Assert.True(vm.HasKnownIssue);
        Assert.False(vm.IsCheckingKnownIssue);
        Assert.Equal("Already reported as #42", vm.KnownIssueTitle);
        Assert.NotEmpty(vm.KnownIssueText);

        await vm.OpenKnownIssueCommand.ExecuteAsync(null);

        Assert.Equal(issue.Url.AbsoluteUri, opened);
        Assert.Equal(vm.Report.ToMarkdown(), clipboard);
        Assert.Contains("crash-abc123", clipboard, StringComparison.Ordinal);
        Assert.True(reported);
        Assert.True(submitted);
    }

    [AvaloniaFact]
    public async Task OrdinaryFeedbackNeverAsksGitHub()
    {
        var asked = false;
        var vm = new FeedbackViewModel("diag", "v", findKnownIssue: (_, _) => { asked = true; return Task.FromResult<KnownIssue?>(null); });

        await vm.StartKnownIssueCheck(TestContext.Current.CancellationToken);

        Assert.False(asked);
        Assert.False(vm.HasKnownIssue);
        Assert.Null(vm.Report.Signature);
    }

    [AvaloniaFact]
    public void TheDialogShowsAKnownIssue()
    {
        var vm = new FeedbackViewModel("diag", "Toucan 1.0.0", "Crash: boom", signature: "crash-abc123")
        {
            KnownIssue = new KnownIssue(42, "[crash-abc123] boom", new Uri("https://github.com/rasyidf/Toucan/issues/42"), IsOpen: false),
        };
        var dialog = new FeedbackDialog(vm);
        dialog.Show();

        var bar = dialog.GetVisualDescendants().OfType<FluentAvalonia.UI.Controls.FAInfoBar>().Single();
        Assert.True(bar.IsOpen);
        Assert.Equal("Reported before as #42", bar.Title);
        dialog.Close();
    }

    private static InvalidOperationException Thrown()
    {
        try
        {
            throw new InvalidOperationException("boom");
        }
        catch (InvalidOperationException e)
        {
            return e;
        }
    }

}
