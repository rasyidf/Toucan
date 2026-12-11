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
        var text = File.ReadAllText(path);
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

        Assert.Contains("DEBUG [Toucan.Test] now written", File.ReadAllText(sink.CurrentPath!), StringComparison.Ordinal);
    }

    [Fact]
    public void RollsOverAtTheSizeLimitAndKeepsAppendingAfterARestart()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 11, 9, 30, 0, TimeSpan.Zero));
        using (var sink = new RollingFileSink(_folder, s => s, clock) { MaxFileBytes = 200 })
        {
            for (var i = 0; i < 6; i++) sink.Write(LogLevel.Information, "Toucan", new string('x', 60));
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

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
