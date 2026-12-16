using Microsoft.Extensions.Logging;
using Toucan.Core.Logging;
using Toucan.Core.Plugins;
using Xunit;

namespace Toucan.Core.Tests.Logging;

// These tests call the logger on purpose, including below its level.
#pragma warning disable CA1873

/// <summary>The rolling log file, the level switch, and the crash marker.</summary>
public sealed class LoggingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("toucan-logs-").FullName;

    public void Dispose() => TempFolder.TryDelete(_folder);

    private static string ReadLiveLog(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [Fact]
    public void WritesOneRedactedLinePerEntryToTodaysFile()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 30, 0, TimeSpan.Zero));
        var diagnostics = new DiagnosticsService();
        diagnostics.RegisterSecret("hunter2-secret");
        using var sink = new RollingFileSink(_folder, diagnostics.Redact, clock);
        using var provider = new FileLoggerProvider(sink);

        var logger = provider.CreateLogger("Toucan.Test");
        logger.LogInformation("Signed in with {Value}", "hunter2-secret");
        logger.LogDebug("Below the level: not written");
        logger.LogError(new InvalidOperationException("boom"), "Save failed");

        var path = Path.Combine(_folder, "toucan-20261211.log");
        Assert.Equal(path, sink.CurrentPath);
        var text = ReadLiveLog(path);
        Assert.Contains("INFO  [Toucan.Test] Signed in with [redacted]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2-secret", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Below the level", text, StringComparison.Ordinal);
        Assert.Contains("ERROR [Toucan.Test] Save failed", text, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException: boom", text, StringComparison.Ordinal);
    }

    [Fact]
    public void LevelCanBeLoweredWhileRunning()
    {
        using var sink = new RollingFileSink(_folder);
        using var provider = new FileLoggerProvider(sink);
        var logger = provider.CreateLogger("Toucan.Test");
        Assert.False(logger.IsEnabled(LogLevel.Debug));

        provider.MinLevel = LogLevel.Debug;
        logger.LogDebug("now written");

        Assert.Contains("DEBUG [Toucan.Test] now written", ReadLiveLog(sink.CurrentPath!), StringComparison.Ordinal);
    }

    [Fact]
    public void RollsOverAtTheSizeLimitAndKeepsAppendingAfterARestart()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 30, 0, TimeSpan.Zero));
        using (var sink = new RollingFileSink(_folder, s => s, clock) { MaxFileBytes = 200 })
        {
            for (var i = 0; i < 6; i++) sink.Write(LogLevel.Information, "Toucan", $"{i} {new string('x', 60)}");
        }
        var files = Directory.GetFiles(_folder).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.True(files.Count >= 3, string.Join(", ", files));
        Assert.Contains("toucan-20261211.log", files);
        Assert.Contains("toucan-20261211.1.log", files);
        Assert.All(Directory.GetFiles(_folder), f => Assert.True(new FileInfo(f).Length <= 200));

        // A second run the same day continues in the last file that has room, not the first.
        var before = Directory.GetFiles(_folder).Length;
        using (var again = new RollingFileSink(_folder, s => s, clock) { MaxFileBytes = 200 }) again.Write(LogLevel.Information, "Toucan", "short");
        Assert.InRange(Directory.GetFiles(_folder).Length, before, before + 1);
    }

    [Fact]
    public void DeletesFilesOlderThanTheRetentionOnTheFirstWriteOfADay()
    {
        File.WriteAllText(Path.Combine(_folder, "toucan-20261201.log"), "old");
        File.WriteAllText(Path.Combine(_folder, "toucan-20261205.1.log"), "kept");
        File.WriteAllText(Path.Combine(_folder, "notes.log"), "not ours");
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));

        using var sink = new RollingFileSink(_folder, s => s, clock) { RetainedDays = 7 };
        sink.Write(LogLevel.Information, "Toucan", "hello");

        Assert.False(File.Exists(Path.Combine(_folder, "toucan-20261201.log")));
        Assert.True(File.Exists(Path.Combine(_folder, "toucan-20261205.1.log")));
        Assert.True(File.Exists(Path.Combine(_folder, "notes.log")));
    }

    [Fact]
    public void AFolderThatCannotBeCreatedNeverThrows()
    {
        var blocker = Path.Combine(_folder, "file");
        File.WriteAllText(blocker, "a file where the log folder should be");
        using var sink = new RollingFileSink(Path.Combine(blocker, "logs"));

        sink.Write(LogLevel.Error, "Toucan", "lost, but no exception");

        Assert.Null(sink.CurrentPath);
    }

    [Theory]
    [InlineData("debug", LogLevel.Debug)]
    [InlineData(" Info ", LogLevel.Information)]
    [InlineData("WARN", LogLevel.Warning)]
    [InlineData("trace", LogLevel.Trace)]
    [InlineData("off", LogLevel.None)]
    [InlineData("loud", null)]
    [InlineData(null, null)]
    public void ParsesLevelNames(string? value, LogLevel? expected) => Assert.Equal(expected, LogFolder.ParseLevel(value));

    [Fact]
    public void TheEnvironmentVariableWinsOverTheFallback()
    {
        Assert.Equal(LogLevel.Trace, LogFolder.ResolveLevel(LogLevel.Warning, name => name == LogFolder.LevelVariable ? "trace" : null));
        Assert.Equal(LogLevel.Warning, LogFolder.ResolveLevel(LogLevel.Warning, _ => "nonsense"));
        Assert.Equal(LogLevel.Warning, LogFolder.ResolveLevel(LogLevel.Warning, _ => null));
    }

    [Fact]
    public void TailReturnsTheLastLinesOfTheNewestFile()
    {
        File.WriteAllText(Path.Combine(_folder, "toucan-20261210.log"), "older\n");
        File.SetLastWriteTimeUtc(Path.Combine(_folder, "toucan-20261210.log"), DateTime.UtcNow.AddDays(-1));
        File.WriteAllText(Path.Combine(_folder, "toucan-20261211.log"), string.Join('\n', Enumerable.Range(1, 10).Select(i => $"line {i}")) + "\n");

        var newest = LogFolder.Newest(_folder);

        Assert.EndsWith("toucan-20261211.log", newest, StringComparison.Ordinal);
        Assert.Equal("line 8\nline 9\nline 10", LogFolder.Tail(newest, 3));
        Assert.Equal(string.Empty, LogFolder.Tail(null));
        Assert.Null(LogFolder.Newest(Path.Combine(_folder, "missing")));
    }

    [Fact]
    public void CrashMarkerIsRedactedAndReadOnlyOnce()
    {
        var diagnostics = new DiagnosticsService();
        diagnostics.RegisterSecret("tok_abcdef");
        CrashMarker.Write(_folder, new InvalidOperationException("failed with tok_abcdef"), "AppDomain", diagnostics.Redact);

        var crash = CrashMarker.Take(_folder);

        Assert.NotNull(crash);
        Assert.Contains("(AppDomain)", crash, StringComparison.Ordinal);
        Assert.Contains("System.InvalidOperationException: failed with [redacted]", crash, StringComparison.Ordinal);
        Assert.Null(CrashMarker.Take(_folder));
    }

    [Fact]
    public void TheFolderStaysWithinItsLimitDeletingTheOldestFilesEvenToday()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        using var sink = new RollingFileSink(_folder, s => s, clock) { MaxFileBytes = 1000, MaxTotalBytes = 4000 };

        for (var i = 0; i < 500; i++) sink.Write(LogLevel.Information, "Toucan", $"entry {i:D4} {new string('x', 40)}");

        var files = LogFolder.Files(_folder);
        Assert.True(files.Sum(f => f.Length) <= 4000, $"{files.Sum(f => f.Length)} bytes in {files.Count} files");
        Assert.All(files, f => Assert.True(f.Length <= 1000));
        // The newest entry is kept, the oldest ones went first, and numbering only goes up.
        Assert.Contains("entry 0499", ReadLiveLog(sink.CurrentPath!), StringComparison.Ordinal);
        Assert.DoesNotContain(files, f => ReadLiveLog(f.Path).Contains("entry 0000", StringComparison.Ordinal));
        Assert.Equal(files.Select(f => f.Roll).Order(), files.Select(f => f.Roll));
        Assert.Equal(files[^1].Path, sink.CurrentPath);
    }

    [Fact]
    public void AFileIsAtMostAQuarterOfTheFolderLimit()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        using var sink = new RollingFileSink(_folder, s => s, clock) { MaxFileBytes = 1_000_000, MaxTotalBytes = 2000 };

        for (var i = 0; i < 100; i++) sink.Write(LogLevel.Information, "Toucan", $"entry {i:D4} {new string('x', 40)}");

        Assert.All(LogFolder.Files(_folder), f => Assert.True(f.Length <= 500, $"{f.Path}: {f.Length}"));
        Assert.True(LogFolder.Files(_folder).Sum(f => f.Length) <= 2000);
    }

    [Fact]
    public void LoweringTheLimitTrimsTheFolderAtOnce()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        using var sink = new RollingFileSink(_folder, s => s, clock) { MaxFileBytes = 1000, MaxTotalBytes = 20_000 };
        for (var i = 0; i < 300; i++) sink.Write(LogLevel.Information, "Toucan", $"entry {i:D4} {new string('x', 40)}");
        Assert.True(LogFolder.Files(_folder).Sum(f => f.Length) > 8000);

        sink.MaxTotalBytes = 3000;

        Assert.True(LogFolder.Files(_folder).Sum(f => f.Length) <= 3000);
        Assert.True(File.Exists(sink.CurrentPath));
    }

    [Fact]
    public void RollNumbersKeepGoingPastAThousandAndAfterTheFirstFilesWereDeleted()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        File.WriteAllText(Path.Combine(_folder, "toucan-20261211.1000.log"), new string('x', 990));

        using (var sink = new RollingFileSink(_folder, s => s, clock) { MaxFileBytes = 1000 })
            sink.Write(LogLevel.Information, "Toucan", "after the thousandth file");

        Assert.Contains("after the thousandth file", File.ReadAllText(Path.Combine(_folder, "toucan-20261211.1001.log")), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_folder, "toucan-20261211.log")));
    }

    [Fact]
    public void AVeryLargeEntryIsCutWithANote()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        using var sink = new RollingFileSink(_folder, s => s, clock) { MaxEntryLength = 100 };

        sink.Write(LogLevel.Error, "Toucan", new string('p', 1000));

        var text = ReadLiveLog(sink.CurrentPath!);
        Assert.Contains("(entry cut: 915 more characters)", text, StringComparison.Ordinal);
        Assert.True(text.Length < 250, text);
    }

    [Fact]
    public void RepeatedEntriesAreCountedAndReportedInOneLine()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        var error = new InvalidOperationException("storm");
        using (var sink = new RollingFileSink(_folder, s => s, clock))
        {
            // Two errors alternating, as the dispatcher and the unobserved-task handler report one failure.
            for (var i = 0; i < 50; i++)
            {
                sink.Write(LogLevel.Critical, "Toucan.Unhandled", "Unhandled exception (Dispatcher)", error);
                sink.Write(LogLevel.Critical, "Toucan.Unhandled", "Unhandled exception (UnobservedTaskException)", error);
                clock.Now = clock.Now.AddMilliseconds(500);
            }
            // The storm stopped: the next entry, a minute later, brings the counts.
            clock.Now = clock.Now.AddMinutes(1);
            sink.Write(LogLevel.Information, "Toucan", "calm again");
            sink.Write(LogLevel.Warning, "Toucan", "pending at exit");
            sink.Write(LogLevel.Warning, "Toucan", "pending at exit");
        }

        var lines = File.ReadAllLines(Directory.GetFiles(_folder).Single());
        Assert.Equal(2, lines.Count(l => l.Contains("CRIT  [Toucan.Unhandled] Unhandled exception (", StringComparison.Ordinal)));
        Assert.Contains(lines, l => l.Contains("CRIT  [Toucan.Unhandled] (repeated 49 more times since 09:00:00) Unhandled exception (Dispatcher)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("(repeated 49 more times since 09:00:00) Unhandled exception (UnobservedTaskException)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.EndsWith("INFO  [Toucan] calm again", StringComparison.Ordinal));
        // Counts still open when the app exits are written on dispose.
        Assert.Contains(lines, l => l.Contains("WARN  [Toucan] (repeated 1 more time since", StringComparison.Ordinal));
    }

    [Fact]
    public void AnEntryRepeatingForLongerThanTheWindowIsWrittenAgainEachWindow()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero));
        using (var sink = new RollingFileSink(_folder, s => s, clock))
        {
            for (var i = 0; i < 180; i++)
            {
                sink.Write(LogLevel.Warning, "Toucan", "still failing");
                clock.Now = clock.Now.AddSeconds(1);
            }
        }

        var lines = File.ReadAllLines(Directory.GetFiles(_folder).Single());
        Assert.Equal(3, lines.Count(l => l.EndsWith("WARN  [Toucan] still failing", StringComparison.Ordinal)));
        Assert.Equal(3, lines.Count(l => l.Contains("(repeated 59 more times since", StringComparison.Ordinal)));
    }

    [Fact]
    public void AMonthOfUseStaysWithinTheLimitsAndTheRetention()
    {
        var clock = new Clock(new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero));
        using var sink = new RollingFileSink(_folder, s => s, clock) { MaxFileBytes = 2000, MaxTotalBytes = 20_000 };

        for (var day = 0; day < 30; day++)
        {
            // A busy day: two hundred different entries, across midnight for the last ones.
            for (var i = 0; i < 200; i++)
            {
                sink.Write(LogLevel.Information, "Toucan", $"day {day:D2} entry {i:D3}");
                clock.Now = clock.Now.AddMinutes(7);
            }
            Assert.True(LogFolder.Files(_folder).Sum(f => f.Length) <= 20_000);
        }

        var files = LogFolder.Files(_folder);
        var today = DateOnly.FromDateTime(clock.Now.DateTime);
        Assert.All(files, f => Assert.True(f.Date > today.AddDays(-7), f.Path));
        Assert.All(files, f => Assert.True(f.Length <= 2000));
        Assert.Equal(sink.CurrentPath, files[^1].Path);
    }

    [Fact]
    public void RecentReadsAcrossFilesAndIgnoresOtherNames()
    {
        File.WriteAllText(Path.Combine(_folder, "toucan-20261211.log"), string.Join('\n', Enumerable.Range(1, 10).Select(i => $"old {i}")) + "\n");
        File.WriteAllText(Path.Combine(_folder, "toucan-20261211.1.log"), "new 1\nnew 2\n");
        File.WriteAllText(Path.Combine(_folder, "toucan-20261211.x.log"), "not ours\n");
        File.WriteAllText(Path.Combine(_folder, "toucan-2026.log"), "not ours\n");

        Assert.Equal(["toucan-20261211.log", "toucan-20261211.1.log"], LogFolder.Files(_folder).Select(f => Path.GetFileName(f.Path)));
        Assert.Equal("old 8\nold 9\nold 10\nnew 1\nnew 2", LogFolder.Recent(_folder, 5));
        Assert.Equal("new 2", LogFolder.Recent(_folder, 1));
        Assert.Equal(string.Empty, LogFolder.Recent(Path.Combine(_folder, "missing")));
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
