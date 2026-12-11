using Microsoft.Extensions.Logging;

namespace Toucan.Core.Logging;

/// <summary>An <see cref="ILoggerProvider"/> that writes every logger's entries at or above <see cref="MinLevel"/> to a <see cref="RollingFileSink"/>.</summary>
/// <remarks>The provider does not own the sink: the host keeps it for crash logging and disposes it on exit.</remarks>
[ProviderAlias("ToucanFile")]
public sealed class FileLoggerProvider(RollingFileSink sink, LogLevel minLevel = LogLevel.Information) : ILoggerProvider
{
    public RollingFileSink Sink { get; } = sink ?? throw new ArgumentNullException(nameof(sink));

    /// <summary>The lowest level written. The host may change it while running (Settings → Detailed logging).</summary>
    public LogLevel MinLevel { get; set; } = minLevel;

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose() { }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= provider.MinLevel;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (!IsEnabled(logLevel)) return;
            var message = formatter(state, exception);
            if (eventId.Id != 0) message = $"({eventId.Id}) {message}";
            provider.Sink.Write(logLevel, category, message, exception);
        }
    }
}
