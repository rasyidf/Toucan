using System.Text.Json;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.Services;
using Toucan.Core.Feedback;
using Toucan.Core.Logging;
using Toucan.Core.Plugins;
using Toucan.Core.Updates;
using Toucan.Plugins;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>Updates the user can trace: what changed, what fell back, and which release fixes a crash.</summary>
public sealed class UpdateTraceTests
{
    [AvaloniaTheory]
    [InlineData(VersionChangeKind.Upgrade, 1)]
    [InlineData(VersionChangeKind.Downgrade, 1)]
    [InlineData(VersionChangeKind.FirstRun, 0)]
    [InlineData(VersionChangeKind.Same, 0)]
    public void OnlyPreviouslyTrustedPluginFailuresAreAnnounced(VersionChangeKind kind, int count)
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        var policy = new FilePluginPolicyStore(Path.Combine(host.Root, "policy.json"));
        PluginLoadResult Plugin(string id, PluginStatus status, bool known = true)
        {
            if (known) policy.Trust(id, "previous");
            return new PluginLoadResult(id, status, new PluginManifest
            {
                Id = id,
                Name = "Name " + id,
                Version = "1.0.0",
                ApiVersion = "1.0",
                EntryAssembly = "test.dll"
            }, "reason " + id);
        }
        PluginLoadResult[] plugins = [
            Plugin("legacy", PluginStatus.Rejected), Plugin("broken", PluginStatus.Failed),
            Plugin("desktop", PluginStatus.Loaded), Plugin("partial", PluginStatus.Loaded),
            Plugin("duplicate", PluginStatus.Rejected), Plugin("duplicate", PluginStatus.Loaded),
            Plugin("off", PluginStatus.Rejected), Plugin("unknown", PluginStatus.Failed, false),
            Plugin("changed", PluginStatus.NeedsTrust)];
        policy.SetEnabled("off", false);
        vm.ShowPluginChanges(new VersionChange(kind, "1.0.0", "1.0.1"), plugins, policy,
            [new("desktop", DesktopLoadStatus.Incompatible, "wrong contract"), new("partial", DesktopLoadStatus.Failed, "missing DLL")]);
        var notices = host.Services.GetRequiredService<INotificationCenter>().History;
        Assert.Equal(count, notices.Count);
        if (count == 0) return;
        var notice = Assert.Single(notices).Content;
        Assert.Equal(BuiltInCommands.IdFor("Settings", "Plugins"), notice.ActionCommandId);
        Assert.Contains("Name legacy: reason legacy", notice.Message);
        Assert.Contains("Name broken: reason broken", notice.Message);
        Assert.Contains("wrong contract", notice.Message);
        Assert.Contains("missing DLL", notice.Message);
        Assert.Equal(4, notice.Message!.Split('\n').Length);
    }

    [AvaloniaTheory]
    [InlineData("skipped", null, "Another copy")]
    [InlineData("failed", "preflight", "self-check")]
    [InlineData("failed", "setup", "Windows setup")]
    public void UnsuccessfulInstallationOffersRetry(string step, string? failedAt, string reason)
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        vm.ReportInstallation(new UpdateResult("1.0.0", "1.0.1", "windows-installer", step, null, failedAt));
        var notice = Assert.Single(host.Services.GetRequiredService<INotificationCenter>().History).Content;
        Assert.Contains(reason, notice.Message);
        Assert.Equal("Retry", notice.ActionLabel);
    }

    private const string CrashMarker = "2026-12-11T09:00:00+07:00 (AppDomain)\nSystem.InvalidOperationException: boom\n   at Toucan.Core.Services.ProjectService.Write(String path)";

    private static string Releases(params (string Tag, bool Pre, string Body)[] releases) =>
        JsonSerializer.Serialize(releases.Select(r => new Dictionary<string, object>
        {
            ["tag_name"] = r.Tag,
            ["prerelease"] = r.Pre,
            ["draft"] = false,
            ["html_url"] = $"https://github.com/rasyidf/Toucan/releases/tag/{r.Tag}",
            ["body"] = r.Body,
        }));

    private static IReadOnlyList<Release> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return UpdateService.ParseReleases(doc.RootElement);
    }

    [Fact]
    public void TheFirstNewerReleaseThatMentionsTheSignatureIsTheFix()
    {
        var releases = Parse(Releases(
            ("v1.0.3", false, "### Fixed\n- **Export** — No longer fails (crash-3f9a2b)."),
            ("v1.0.2", false, "### Fixed\n- **Saving** — A crash while saving is fixed (crash-3f9a2b, [#42](https://github.com/x/y/issues/42))."),
            ("v1.0.1", false, "### Fixed\n- Something else (crash-000000)."),
            ("v1.0.0", false, "- An old fix (crash-3f9a2b).")));

        var fix = UpdateService.FindFix(releases, "1.0.0", includePreview: false, "crash-3f9a2b", issue: null);

        Assert.NotNull(fix);
        Assert.Equal("1.0.2", fix.Version);
        Assert.Equal("Saving — A crash while saving is fixed (crash-3f9a2b, #42).", fix.Line);
        Assert.Equal(new Uri("https://github.com/rasyidf/Toucan/releases/tag/v1.0.2"), fix.Url);
    }

    [Fact]
    public void IssuesMatchWholeNumbersAndPreReleasesOnlyOnThePreviewChannel()
    {
        var releases = Parse(Releases(
            ("v1.1.0-rc.1", true, "- Fixes #12."),
            ("v1.0.1", false, "- Fixes #123 and &#12; and crash-3f9a2bc.")));

        Assert.Null(UpdateService.FindFix(releases, "1.0.0", includePreview: false, "crash-3f9a2b", issue: 12));
        Assert.Equal("1.1.0-rc.1", UpdateService.FindFix(releases, "1.0.0", includePreview: true, null, issue: 12)?.Version);
        Assert.Equal("1.0.1", UpdateService.FindFix(releases, "1.0.0", includePreview: false, null, issue: 123)?.Version);
        Assert.Null(UpdateService.FindFix(releases, "1.0.1", includePreview: false, null, issue: 123));
    }

    [Fact]
    public void DraftsBadTagsAndOddFieldsAreSkipped()
    {
        var releases = Parse("""
            [
              {"tag_name": "v2.0.0", "draft": true, "body": "x"},
              {"tag_name": "nightly", "body": "x"},
              {"tag_name": "v1.2.0", "prerelease": "yes", "html_url": 5, "body": null},
              "not a release"
            ]
            """);

        var release = Assert.Single(releases);
        Assert.Equal("1.2.0", release.Version.ToString());
        Assert.False(release.IsPreview);
        Assert.Equal(new Uri(UpdateService.ReleasesUrl), release.Url);
        Assert.Equal(string.Empty, release.Notes);
    }

    [AvaloniaFact]
    public async Task ACrashFixedInANewerReleaseOffersTheUpdateFirst()
    {
        using var host = new TestHost();
        var signature = CrashSignature.Compute(CrashMarker);
        host.Releases.Json = Releases(("v99.0.0", false, $"### Fixed\n- **Saving** — No longer crashes ({signature})."));
        var vm = host.CreateViewModel();
        host.Messages.ChoiceAnswer = ChoiceResult.Cancel;

        await vm.OfferCrashReportAsync(CrashMarker);

        var message = Assert.Single(host.Messages.Choices);
        Assert.Contains("Toucan 99.0.0 fixes this: Saving — No longer crashes", message, StringComparison.Ordinal);
        Assert.Empty(host.Messages.Confirmations);
        Assert.Empty(host.Dialogs.Feedback);
        // Not now: the same crash in this version is not asked about again.
        await vm.OfferCrashReportAsync(CrashMarker);
        Assert.Single(host.Messages.Choices);
    }

    [AvaloniaFact]
    public async Task ReportingAnywayOpensTheFormAndNoMatchKeepsTheUsualPrompt()
    {
        using var host = new TestHost();
        var error = new InvalidOperationException("boom");
        try { throw error; } catch (InvalidOperationException) { }
        var signature = CrashSignature.Compute(error);
        host.Releases.Json = Releases(("v99.0.0", false, $"- Fixed ({signature})."));
        var vm = host.CreateViewModel();
        host.Messages.ChoiceAnswer = ChoiceResult.Secondary;

        await vm.OfferErrorReportAsync(error);

        Assert.Single(host.Messages.Choices);
        Assert.Equal(signature, Assert.Single(host.Dialogs.Feedback).Signature);

        host.Releases.Json = "[]";
        using var other = new TestHost();
        var plain = other.CreateViewModel();
        other.Messages.ConfirmAnswer = false;
        await plain.OfferErrorReportAsync(new InvalidOperationException("other"));
        Assert.Empty(other.Messages.Choices);
        Assert.Single(other.Messages.Confirmations);
    }

    [AvaloniaFact]
    public void AnUpdateIsAnnouncedWithItsReleaseNotesAndFallbacksInOneNotice()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        var center = host.Services.GetRequiredService<Toucan.Core.Plugins.INotificationCenter>();
        var fallbacks = new[]
        {
            new Fallback(DateTimeOffset.Now, "Settings", "settings.json could not be read; Toucan started with the default settings", "/x/settings.json.corrupt-20261211"),
            new Fallback(DateTimeOffset.Now, "Accounts", "accounts.json was saved by a newer Toucan"),
        };

        vm.ShowStartupNotices(new VersionChange(VersionChangeKind.Upgrade, "0.26.0", "1.0.0"), fallbacks);

        var updated = Assert.Single(center.History, n => n.Content.Title.Contains("Updated to Toucan 1.0.0", StringComparison.Ordinal));
        Assert.Contains("Updated from 0.26.0", updated.Content.Message, StringComparison.Ordinal);
        Assert.Equal(BuiltInCommands.IdFor("Help", "Release Notes"), updated.Content.ActionCommandId);
        var notice = Assert.Single(center.History, n => n.Content.Title.Contains("set aside", StringComparison.Ordinal));
        Assert.Contains("Toucan 1.0.0 could not use some of what the previous version left", notice.Content.Message, StringComparison.Ordinal);
        Assert.Contains("• Settings: settings.json could not be read; Toucan started with the default settings (kept as settings.json.corrupt-20261211)", notice.Content.Message, StringComparison.Ordinal);
        Assert.Contains("• Accounts: accounts.json was saved by a newer Toucan", notice.Content.Message, StringComparison.Ordinal);
        Assert.Equal(BuiltInCommands.IdFor("Help", "Send Feedback"), notice.Content.ActionCommandId);
    }

    [AvaloniaFact]
    public void TheSameVersionWithNothingSetAsideSaysNothing()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        var center = host.Services.GetRequiredService<Toucan.Core.Plugins.INotificationCenter>();

        vm.ShowStartupNotices(new VersionChange(VersionChangeKind.Same, "1.0.0", "1.0.0"), []);
        vm.ShowStartupNotices(new VersionChange(VersionChangeKind.Downgrade, "1.1.0", "1.0.0"), []);

        Assert.Empty(center.History);
    }

    [AvaloniaFact]
    public async Task AReportNamesTheVersionsThatRanHere()
    {
        using var host = new TestHost();
        var history = host.Services.GetRequiredService<VersionHistory>();
        history.Record("0.26.0", new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero));
        App.RecordVersion(history);
        var vm = host.CreateViewModel();
        host.Messages.ConfirmAnswer = true;

        await vm.OfferCrashReportAsync(CrashMarker);

        var diagnostics = Assert.Single(host.Dialogs.Feedback).Diagnostics;
        Assert.Contains($"Version: {UpdateService.CurrentVersion} first started", diagnostics, StringComparison.Ordinal);
        Assert.Contains("Version: 0.26.0 first started 2026-11-01 08:00 UTC", diagnostics, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAppVersionKeepsItsPreReleaseLabel()
    {
        Assert.True(ReleaseVersion.TryParse(UpdateService.CurrentVersion, out _));
        Assert.Equal(typeof(UpdateService).Assembly.GetName().Version!.ToString(3), ReleaseVersion.TryParse(UpdateService.CurrentVersion, out var v) ? v.Core.ToString(3) : "");
    }
}
