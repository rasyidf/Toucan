using Toucan.Core.Feedback;
using Toucan.Core.Logging;
using Toucan.Core.Plugins;
using Toucan.Core.Services;
using Toucan.Core.Updates;
using Xunit;

namespace Toucan.Core.Tests.Logging;

/// <summary>The version history, fallbacks and setting aside unreadable files.</summary>
public sealed class UpdateTraceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("toucan-updates-").FullName;
    private static readonly DateTimeOffset s_now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    public void Dispose() => TempFolder.TryDelete(_folder);

    [Fact]
    public void TheHistoryTellsAFirstRunASameVersionAnUpgradeAndADowngrade()
    {
        var history = new VersionHistory(Path.Combine(_folder, "version-history.json"));

        Assert.Equal(new VersionChange(VersionChangeKind.FirstRun, null, "1.0.0-rc.1"), history.Record("1.0.0-rc.1", s_now));
        Assert.Equal(VersionChangeKind.Same, history.Record("1.0.0-rc.1", s_now.AddHours(1)).Kind);
        var upgrade = history.Record("1.0.0-rc.2", s_now.AddDays(1), updated: true);
        Assert.Equal(new VersionChange(VersionChangeKind.Upgrade, "1.0.0-rc.1", "1.0.0-rc.2"), upgrade);
        Assert.True(upgrade.IsNew);
        Assert.Equal(VersionChangeKind.Upgrade, history.Record("1.0.0", s_now.AddDays(2)).Kind);
        Assert.Equal(new VersionChange(VersionChangeKind.Downgrade, "1.0.0", "0.26.0"), history.Record("0.26.0", s_now.AddDays(3)));

        // A new instance reads the same file: the first start of each version, kept once.
        var runs = new VersionHistory(history.Path).Runs;
        Assert.Equal(["1.0.0-rc.1", "1.0.0-rc.2", "1.0.0", "0.26.0"], runs.Select(r => r.Version));
        Assert.Equal("manual", runs[0].How);
        Assert.Equal("updater", runs[1].How);
        Assert.Equal(s_now, runs[0].FirstStarted);
        Assert.Equal("0.26.0 first started 2026-12-14 09:00 UTC", history.Describe()[0]);
    }

    [Fact]
    public void TheHistoryKeepsTheNewestVersions()
    {
        var history = new VersionHistory(Path.Combine(_folder, "version-history.json"));
        for (var i = 0; i < VersionHistory.MaxEntries + 5; i++) history.Record($"1.{i}.0", s_now.AddDays(i));

        var runs = history.Runs;
        Assert.Equal(VersionHistory.MaxEntries, runs.Count);
        Assert.Equal($"1.{VersionHistory.MaxEntries + 4}.0", runs[^1].Version);
    }

    [Fact]
    public void ADamagedHistoryIsSetAsideAndRecordedAsAFallback()
    {
        var path = Path.Combine(_folder, "version-history.json");
        File.WriteAllText(path, "{ not json");
        var history = new VersionHistory(path);

        Assert.Equal(VersionChangeKind.FirstRun, history.Record("1.0.0", s_now).Kind);

        var fallback = Assert.Single(Fallbacks.Shared.All, f => f.KeptAs?.StartsWith(path + ".corrupt-", StringComparison.Ordinal) == true);
        Assert.Equal("Version history", fallback.Area);
        Assert.NotNull(fallback.Error);
        Assert.True(File.Exists(fallback.KeptAs));
        Assert.Equal("1.0.0", Assert.Single(history.Runs).Version);
    }

    [Fact]
    public void SettingAsideMovesTheFileRecordsItAndNeverReplacesAnEarlierCopy()
    {
        var log = new Fallbacks();
        var raised = new List<Fallback>();
        log.Recorded += (_, e) => raised.Add(e.Fallback);
        var path = Path.Combine(_folder, "settings.json");

        File.WriteAllText(path, "first");
        var first = CorruptFile.SetAside(path, "Settings", "could not be read", new FormatException("bad"), s_now, log);
        File.WriteAllText(path, "second");
        var second = CorruptFile.SetAside(path, "Settings", "could not be read", null, s_now, log);

        Assert.Equal(path + ".corrupt-20261211090000", first);
        Assert.NotEqual(first, second);
        Assert.StartsWith(path + ".corrupt-20261211090000-", second, StringComparison.Ordinal);
        Assert.Equal("first", File.ReadAllText(first!));
        Assert.Equal("second", File.ReadAllText(second!));
        Assert.False(File.Exists(path));
        Assert.Equal(2, raised.Count);
        Assert.Equal("Settings: settings.json could not be read (kept as settings.json.corrupt-20261211090000)", raised[0].ToString());
    }

    [Fact]
    public void AFileThatCannotBeMovedIsStillRecorded()
    {
        var log = new Fallbacks();

        var aside = CorruptFile.SetAside(Path.Combine(_folder, "missing.json"), "Accounts", "could not be read", fallbacks: log);

        Assert.Null(aside);
        var fallback = Assert.Single(log.All);
        Assert.Null(fallback.KeptAs);
        Assert.Contains("could not be set aside", fallback.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EachFallbackIsAnnouncedOnce()
    {
        var log = new Fallbacks();
        log.Record("A", "one");
        log.Record("B", "two");

        Assert.Equal(2, log.TakeUnannounced().Count);
        Assert.Empty(log.TakeUnannounced());
        log.Record("C", "three");
        Assert.Equal("C", Assert.Single(log.TakeUnannounced()).Area);
        Assert.Equal(3, log.All.Count);
    }

    [Fact]
    public void AReportCarriesTheUpdatesSection()
    {
        var text = FeedbackDiagnostics.Build(new DiagnosticsService(), catalog: null, _folder, "Toucan 1.0.0", updates: "Version: 1.0.0 first started 2026-12-11 09:00 UTC");

        Assert.Contains("Updates\nVersion: 1.0.0 first started 2026-12-11 09:00 UTC", text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }
}
