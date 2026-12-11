using System.Web;
using Toucan.Core.Feedback;
using Toucan.Core.Plugins;
using Xunit;

namespace Toucan.Core.Tests.Logging;

/// <summary>The feedback report and the pre-filled GitHub issue link.</summary>
public sealed class FeedbackTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("toucan-feedback-").FullName;

    public void Dispose() => TempFolder.TryDelete(_folder);

    [Fact]
    public void ABugFillsTheBugFormFieldsByTheirIds()
    {
        var report = new FeedbackReport(FeedbackKind.Bug, "Save loses comments", "1. Open\n2. Save", "Toucan 1.0.0 (macOS)", "Core: 1.0.0");

        var link = FeedbackLink.Build(report);
        var query = HttpUtility.ParseQueryString(link.Uri.Query);

        Assert.False(link.DiagnosticsOmitted);
        Assert.StartsWith(FeedbackLink.NewIssueUrl + "?", link.Uri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal("bug_report.yml", query["template"]);
        Assert.Equal("Save loses comments", query["title"]);
        Assert.Equal("1. Open\n2. Save", query["what-happened"]);
        Assert.Equal("Toucan 1.0.0 (macOS)", query["version"]);
        Assert.Equal("Core: 1.0.0", query["diagnostics"]);
    }

    [Fact]
    public void AnIdeaUsesTheFeatureFormAndPutsDiagnosticsAfterTheDescription()
    {
        var link = FeedbackLink.Build(new FeedbackReport(FeedbackKind.Idea, "Dark icons", "The icons are hard to see.", "Toucan 1.0.0", "Core: 1.0.0"));
        var query = HttpUtility.ParseQueryString(link.Uri.Query);

        Assert.Equal("feature_request.yml", query["template"]);
        Assert.Equal("The icons are hard to see.\n\nCore: 1.0.0", query["problem"]);
        Assert.Null(query["version"]);
    }

    [Fact]
    public void DiagnosticsTooLongForALinkAreLeftOutAndTheFieldSaysToPaste()
    {
        var report = new FeedbackReport(FeedbackKind.Bug, "Crash", "details", "v", new string('a', 10_000));

        var link = FeedbackLink.Build(report);
        var query = HttpUtility.ParseQueryString(link.Uri.Query);

        Assert.True(link.DiagnosticsOmitted);
        Assert.True(link.Uri.AbsoluteUri.Length <= FeedbackLink.MaxLength);
        Assert.Equal(FeedbackLink.PastePlaceholder, query["diagnostics"]);
        Assert.Equal("details", query["what-happened"]);
    }

    [Fact]
    public void MarkdownHasTheSummaryDetailsAndCollapsedDiagnostics()
    {
        var markdown = new FeedbackReport(FeedbackKind.Bug, "Title", "Steps", "Toucan 1.0.0", "diag").ToMarkdown();

        Assert.StartsWith("## Title", markdown, StringComparison.Ordinal);
        Assert.Contains("**Version:** Toucan 1.0.0", markdown, StringComparison.Ordinal);
        Assert.Contains("<details><summary>Diagnostics</summary>", markdown, StringComparison.Ordinal);
        Assert.Contains("diag", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void DiagnosticsIncludeTheErrorAndTheLogTailAllRedacted()
    {
        File.WriteAllText(Path.Combine(_folder, "toucan-20261211.log"), "INFO  [Toucan] started\nWARN  [Toucan] token=abc123secret\n");
        var diagnostics = new DiagnosticsService();
        diagnostics.RegisterSecret("late-secret-value");

        var text = FeedbackDiagnostics.Build(diagnostics, catalog: null, _folder, "Toucan 1.0.0", "System.Exception: late-secret-value");

        Assert.StartsWith("App: Toucan 1.0.0", text, StringComparison.Ordinal);
        Assert.Contains("Toucan diagnostics", text, StringComparison.Ordinal);
        Assert.Contains("Error", text, StringComparison.Ordinal);
        Assert.Contains("System.Exception: [redacted]", text, StringComparison.Ordinal);
        Assert.Contains("INFO  [Toucan] started", text, StringComparison.Ordinal);
        Assert.Contains("token=[redacted]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("abc123secret", text, StringComparison.Ordinal);
    }
}
