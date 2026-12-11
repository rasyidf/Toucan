using Microsoft.Extensions.Logging;
using Toucan.Avalonia.Services;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>Expected failures are logged at Warning with their exception and shown as before.</summary>
public sealed class ErrorReporterTests
{
    [Fact]
    public async Task ShowLogsTheFailureAndShowsTheSummary()
    {
        var messages = new FakeMessageService();
        var log = new RecordingLoggers();
        var reporter = new ErrorReporter(messages, log);
        var error = new IOException("disk full");

        await reporter.ShowAsync(error, "Export", "Export failed");

        Assert.Equal("Export failed: disk full", Assert.Single(messages.Shown));
        var entry = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal(ErrorReporter.Handled, entry.Id);
        Assert.Same(error, entry.Error);
        Assert.Equal("Toucan.ErrorReporterTests", entry.Category);
        Assert.Contains("Export failed (ShowLogsTheFailureAndShowsTheSummary): IOException: disk full", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutASummaryTheMessageIsShownAlone()
    {
        var messages = new FakeMessageService();
        var log = new RecordingLoggers();

        await new ErrorReporter(messages, log).ShowAsync(new FormatException("bad row 3"), "Import glossary");

        Assert.Equal("bad row 3", Assert.Single(messages.Shown));
        Assert.Contains("Import glossary", Assert.Single(log.Entries).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NoteLogsAndReturnsTheTextToShow()
    {
        var log = new RecordingLoggers();
        var reporter = new ErrorReporter(loggers: log);

        Assert.Equal("Scan failed: denied", reporter.Note(new UnauthorizedAccessException("denied"), "Scan failed"));
        Assert.Equal("denied", reporter.Note(new UnauthorizedAccessException("denied")));
        Assert.Equal(2, log.Entries.Count);
    }

    [Fact]
    public void WithoutALoggerFactoryNothingThrows()
    {
        Assert.Equal("x: y", ErrorReporter.LogOnly.Note(new InvalidOperationException("y"), "x"));
    }

    [Theory]
    [InlineData("/src/Toucan.Avalonia/ViewModels/MainWindowViewModel.File.cs", "Toucan.MainWindowViewModel")]
    [InlineData(@"C:\src\Toucan.Avalonia\Services\SourceSignInFlow.cs", "Toucan.SourceSignInFlow")]
    [InlineData("", "Toucan")]
    public void TheCategoryIsTheCallingType(string source, string category)
    {
        Assert.Equal(category, ErrorReporter.Category(source));
    }

    private sealed record Entry(string Category, LogLevel Level, EventId Id, Exception? Error, string Message);

    private sealed class RecordingLoggers : ILoggerFactory
    {
        public List<Entry> Entries { get; } = [];
        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);
        public void AddProvider(ILoggerProvider provider) { }
        public void Dispose() { }

        private sealed class Logger(RecordingLoggers owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                owner.Entries.Add(new Entry(category, logLevel, eventId, exception, formatter(state, exception)));
        }
    }
}
