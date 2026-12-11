using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Toucan.Core.Logging;
using Toucan.Core.Options;
using Toucan.Core.Plugins;

namespace Toucan.Avalonia.Services;

/// <summary>
/// The desktop app's log: a redacted rolling file under <see cref="LogFolder.Default"/>, started before Avalonia so a
/// crash during startup is still recorded, and the place every unhandled exception ends up.
/// Nothing here runs in tests: only <see cref="Program.Main"/> calls <see cref="Start"/>.
/// </summary>
internal static class AppLogging
{
    private static RollingFileSink? s_sink;
    private static ILoggerFactory? s_factory;

    /// <summary>The file provider for the service container; null until <see cref="Start"/>, so tests log to the console only.</summary>
    public static FileLoggerProvider? FileProvider { get; private set; }

    /// <summary>The folder the app writes logs and crash markers to.</summary>
    public static string Folder => s_sink?.Folder ?? LogFolder.Default;

    /// <summary>Opens the log file and hooks the crash handler that covers threads other than the UI thread.</summary>
    public static void Start()
    {
        if (s_sink is not null) return;
        var options = AppOptions.LoadFromDisk();
        s_sink = new RollingFileSink(LogFolder.Default) { MaxTotalBytes = FolderLimitBytes(options) };
        FileProvider = new FileLoggerProvider(s_sink, FileLevel(options));
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) Crash(ex, "AppDomain", e.IsTerminating);
        };
        Write(LogLevel.Information, "Toucan", $"Toucan {UpdateService.CurrentVersion} starting on {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
        // Settings are read before the log opens, so what fell back then is written now; later ones as they happen.
        foreach (var fallback in Fallbacks.Shared.All) LogFallback(fallback);
        Fallbacks.Shared.Recorded += (_, e) => LogFallback(e.Fallback);
    }

    /// <summary>The event id of every fallback, so they can be found in the log.</summary>
    public static readonly EventId FallbackEvent = new(1001, "Fallback");

    /// <summary>Records something Toucan could not use as it was, and what it did instead.</summary>
    private static void LogFallback(Fallback fallback) =>
        Write(LogLevel.Warning, "Toucan.Fallback", fallback.ToString(), fallback.Error, FallbackEvent);

    /// <summary>Once the container exists: log through it, and redact with its diagnostics service so secrets registered at run time are masked.</summary>
    public static void Attach(IServiceProvider services)
    {
        s_factory = services.GetService<ILoggerFactory>();
        if (s_sink is not null && services.GetService<IDiagnosticsService>() is { } diagnostics) s_sink.Redact = diagnostics.Redact;
    }

    /// <summary>Applies Settings → Detailed logging and the log folder limit without a restart.</summary>
    public static void ApplyOptions(AppOptions options)
    {
        if (FileProvider is not null) FileProvider.MinLevel = FileLevel(options);
        if (s_sink is not null) s_sink.MaxTotalBytes = FolderLimitBytes(options);
    }

    /// <summary>The log folder limit from the settings, kept within what Settings offers.</summary>
    public static long FolderLimitBytes(AppOptions? options) =>
        Math.Clamp(options?.LogFolderLimitMegabytes ?? RollingFileSink.DefaultTotalMegabytes, RollingFileSink.MinTotalMegabytes, RollingFileSink.MaxTotalMegabytes) * 1024L * 1024;

    /// <summary>The file level: TOUCAN_LOG_LEVEL when set, otherwise Debug with Detailed logging on and Information without.</summary>
    public static LogLevel FileLevel(AppOptions options) =>
        LogFolder.ResolveLevel(options?.DetailedLogging == true ? LogLevel.Debug : LogLevel.Information);

    /// <summary>The console level (seen only when the app is started from a terminal): TOUCAN_LOG_LEVEL when set, otherwise Warning.</summary>
    public static LogLevel ConsoleLevel => LogFolder.ResolveLevel(LogLevel.Warning);

    /// <summary>Records an unhandled exception. When the process is going down, also leaves the crash marker for the next start.</summary>
    public static void Crash(Exception exception, string source, bool terminating)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Write(LogLevel.Critical, "Toucan.Unhandled", $"Unhandled exception ({source})", exception);
        if (terminating) CrashMarker.Write(Folder, exception, source, s_sink?.Redact ?? new DiagnosticsService().Redact);
    }

    /// <summary>Records an error the app recovered from, such as a failure while closing.</summary>
    public static void Error(string category, string message, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Write(LogLevel.Error, category, message, exception);
    }

    /// <summary>Records a failure the app expected and recovered from, for <see cref="ErrorReporter"/> before or without a logger factory.</summary>
    public static void Handled(string category, string message, Exception exception) =>
        Write(LogLevel.Warning, category, message, exception, ErrorReporter.Handled);

    /// <summary>Records a milestone worth having in a bug report, such as an update or an update check.</summary>
    public static void Info(string category, string message) => Write(LogLevel.Information, category, message);

    /// <summary>Records something unusual that is not an error, such as quitting without the usual checks.</summary>
    public static void Warn(string category, string message) => Write(LogLevel.Warning, category, message);

    /// <summary>Avalonia's own log, from <c>LogToDelegate</c>.</summary>
    /// <remarks>
    /// Binding warnings are Debug: dozens fire on every start while views attach before their data context is set,
    /// and at Warning they would bury real problems and fill the log tail a feedback report includes.
    /// </remarks>
    public static void FromAvalonia(string line) =>
        Write(line.StartsWith("[Binding]", StringComparison.Ordinal) ? LogLevel.Debug : LogLevel.Warning, "Avalonia", line);

    /// <summary>Flushes and closes the file on exit.</summary>
    public static void Stop()
    {
        Write(LogLevel.Information, "Toucan", "Toucan exiting");
        s_sink?.Dispose();
    }

    private static void Write(LogLevel level, string category, string message, Exception? exception = null, EventId eventId = default)
    {
        if (s_factory is not null)
        {
            // Through the container, so the console sees it too. The text is a value, never a template: Avalonia's lines contain braces.
            var logger = s_factory.CreateLogger(category);
            if (logger.IsEnabled(level)) logger.Log(level, eventId, exception, "{Message}", message);
            return;
        }
        // Same line as FileLoggerProvider writes, event id included.
        if (eventId.Id != 0) message = $"({eventId.Id}) {message}";
        if (FileProvider is { } provider && level >= provider.MinLevel) provider.Sink.Write(level, category, message, exception);
    }
}
