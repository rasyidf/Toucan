using System.Net;
using System.Text.Json;
using Toucan.Core.Feedback;
using Toucan.Core.Plugins;
using Xunit;

namespace Toucan.Core.Tests.Logging;

/// <summary>Crash signatures, the GitHub known-issue search and the local record of reported crashes.</summary>
public sealed class CrashDedupeTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("toucan-crashes-").FullName;

    public void Dispose() => TempFolder.TryDelete(_folder);

    private const string Crash = """
        System.InvalidOperationException: Key 'a.b' not found
           at Toucan.Core.Services.ProjectService.<SaveAsync>d__12.MoveNext() in /Users/someone/src/ProjectService.cs:line 40
           at Toucan.Core.Services.ProjectService.Write(String path) in /Users/someone/src/ProjectService.cs:line 88
           at Toucan.Avalonia.ViewModels.MainWindowViewModel.<>c__DisplayClass5_0.<Save>b__0()
           at System.Threading.Tasks.Task.InnerInvoke()
        """;

    [Fact]
    public void TheSignatureIgnoresTheMessageLineNumbersPathsAndCompilerNumbering()
    {
        var other = Crash
            .Replace("Key 'a.b' not found", "Key 'z' not found", StringComparison.Ordinal)
            .Replace("d__12", "d__7", StringComparison.Ordinal)
            .Replace("line 40", "line 41", StringComparison.Ordinal)
            .Replace("/Users/someone", "C:\\build", StringComparison.Ordinal)
            .Replace("DisplayClass5_0", "DisplayClass9_2", StringComparison.Ordinal);

        var signature = CrashSignature.Compute(Crash);

        Assert.Matches("^crash-[0-9a-f]{6}$", signature);
        Assert.Equal(signature, CrashSignature.Compute(other));
    }

    [Fact]
    public void ADifferentTypeOrPlaceIsADifferentSignature()
    {
        var signature = CrashSignature.Compute(Crash);

        Assert.NotEqual(signature, CrashSignature.Compute(Crash.Replace("InvalidOperationException", "ArgumentException", StringComparison.Ordinal)));
        Assert.NotEqual(signature, CrashSignature.Compute(Crash.Replace("Write(String path)", "Load(String path)", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheCrashMarkerAndTheExceptionGiveTheSameSignature()
    {
        var error = Thrown();
        var marker = "2026-12-11T09:00:00+07:00 (AppDomain)\n" + error;

        Assert.NotNull(CrashSignature.Compute(error));
        Assert.Equal(CrashSignature.Compute(error), CrashSignature.Compute(marker));
    }

    [Fact]
    public void TextWithoutAnExceptionHasNoSignature()
    {
        Assert.Null(CrashSignature.Compute((string?)null));
        Assert.Null(CrashSignature.Compute("the app closed"));
    }

    [Theory]
    [InlineData("at A.B.<SaveAsync>d__12.MoveNext() in /src/B.cs:line 40", "A.B.SaveAsync")]
    [InlineData("at A.B.<>c__DisplayClass5_0.<Load>b__0()", "A.B.Load")]
    [InlineData("at A.B.Run(String x, Int32 y)", "A.B.Run")]
    public void FramesAreNormalized(string frame, string expected) => Assert.Equal(expected, CrashSignature.Normalize(frame));

    [Fact]
    public void ATitleLeadsWithTheSignatureOnce()
    {
        var report = new FeedbackReport(FeedbackKind.Bug, "Crash: boom", "", Signature: "crash-abc123");

        Assert.Equal("[crash-abc123] Crash: boom", report.Title);
        Assert.Equal("crash-abc123 here", (report with { Summary = "crash-abc123 here" }).Title);
        Assert.Contains("crash-abc123", report.ToMarkdown(), StringComparison.Ordinal);
        Assert.Contains("signature=crash-abc123", FeedbackLink.Build(report).Uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public void PickPrefersTheOldestOpenIssueThenTheNewestClosedOne()
    {
        var open = Pick("""
            {"items":[
              {"number":1,"title":"crash-abc123 old","state":"closed","html_url":"https://github.com/o/r/issues/1"},
              {"number":2,"title":"PR","state":"open","html_url":"https://github.com/o/r/pull/2","pull_request":{},"body":"crash-abc123"},
              {"number":3,"title":"unrelated","state":"open","html_url":"https://github.com/o/r/issues/3","body":"crash-zzzzzz"},
              {"number":4,"title":"[crash-abc123] boom","state":"open","html_url":"https://github.com/o/r/issues/4"}
            ]}
            """);
        Assert.Equal(new KnownIssue(4, "[crash-abc123] boom", new Uri("https://github.com/o/r/issues/4"), true), open);

        var closed = Pick("""
            {"items":[
              {"number":1,"title":"a","state":"closed","html_url":"https://github.com/o/r/issues/1","body":"crash-abc123"},
              {"number":5,"title":"b","state":"closed","html_url":"https://github.com/o/r/issues/5","body":"Crash signature: crash-abc123"}
            ]}
            """);
        Assert.Equal(5, closed?.Number);
        Assert.False(closed?.IsOpen);

        Assert.Null(Pick("""{"items":[]}"""));
        Assert.Null(Pick("""{"message":"API rate limit exceeded"}"""));
    }

    [Fact]
    public async Task TheLookupSendsOnlyTheSignatureAndFailuresMeanNotFound()
    {
        var handler = new Handler(HttpStatusCode.OK, """{"items":[{"number":7,"title":"[crash-abc123] x","state":"open","html_url":"https://github.com/rasyidf/Toucan/issues/7"}]}""");
        using var http = new HttpClient(handler);

        var issue = await new KnownIssueLookup(http).FindAsync("crash-abc123", TestContext.Current.CancellationToken);

        Assert.Equal(7, issue?.Number);
        var query = Uri.UnescapeDataString(Assert.Single(handler.Requests).Query);
        Assert.Contains("repo:rasyidf/Toucan is:issue \"crash-abc123\"", query, StringComparison.Ordinal);

        using var failing = new HttpClient(new Handler(HttpStatusCode.Forbidden, "{}"));
        Assert.Null(await new KnownIssueLookup(failing).FindAsync("crash-abc123", TestContext.Current.CancellationToken));
        using var garbage = new HttpClient(new Handler(HttpStatusCode.OK, "<html>"));
        Assert.Null(await new KnownIssueLookup(garbage).FindAsync("crash-abc123", TestContext.Current.CancellationToken));
        // Anything that is not a signature never leaves the machine.
        Assert.Null(await new KnownIssueLookup(http).FindAsync("my secret text", TestContext.Current.CancellationToken));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public void TheStoreRemembersPerSignatureAndVersion()
    {
        var path = Path.Combine(_folder, "reported.json");
        var store = new ReportedCrashStore(path);

        Assert.True(store.ShouldAsk("crash-abc123", "1.0.0"));
        store.Remember("crash-abc123", "1.0.0", CrashOutcome.Dismissed);
        store.Remember("crash-abc123", "1.0.0", CrashOutcome.Reported);

        var reopened = new ReportedCrashStore(path);
        Assert.False(reopened.ShouldAsk("crash-abc123", "1.0.0"));
        Assert.Equal(CrashOutcome.Reported, reopened.Find("crash-abc123", "1.0.0")?.Outcome);
        Assert.True(reopened.ShouldAsk("crash-abc123", "1.1.0"));
        Assert.True(reopened.ShouldAsk("crash-ffffff", "1.0.0"));
        Assert.True(reopened.ShouldAsk(null, "1.0.0"));
    }

    [Fact]
    public void TheStoreKeepsTheNewestEntriesAndSurvivesADamagedFile()
    {
        var path = Path.Combine(_folder, "reported.json");
        var store = new ReportedCrashStore(path);
        var start = DateTimeOffset.Parse("2026-01-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        for (var i = 0; i <= ReportedCrashStore.MaxEntries; i++)
            store.Remember($"crash-{i:x6}", "1.0.0", CrashOutcome.Dismissed, start.AddMinutes(i));

        Assert.True(store.ShouldAsk("crash-000000", "1.0.0"));
        Assert.False(store.ShouldAsk($"crash-{ReportedCrashStore.MaxEntries:x6}", "1.0.0"));

        File.WriteAllText(path, "{ not json");
        Assert.True(store.ShouldAsk("crash-000001", "1.0.0"));
        store.Remember("crash-000001", "1.0.0", CrashOutcome.Reported);
        Assert.False(store.ShouldAsk("crash-000001", "1.0.0"));
    }

    private static KnownIssue? Pick(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return KnownIssueLookup.Pick(doc.RootElement, "crash-abc123");
    }

    private static string Thrown()
    {
        try
        {
            throw new InvalidOperationException("boom");
        }
        catch (InvalidOperationException e)
        {
            return e.ToString();
        }
    }

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
