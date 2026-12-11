using System.Text;
using Microsoft.Extensions.Logging;
using Toucan.Core.Services;

namespace Toucan.Core.Logging;

/// <summary>Where Toucan keeps its logs, how the log level is chosen, and reading back the newest log.</summary>
public static class LogFolder
{
    /// <summary>The environment variable that overrides the log level: trace, debug, information, warning, error, critical or none.</summary>
    public const string LevelVariable = "TOUCAN_LOG_LEVEL";

    /// <summary><c>&lt;UserData&gt;/Toucan/logs</c>, next to the settings.</summary>
    public static string Default => Path.Combine(UserDataFolder.Root, "Toucan", "logs");

    /// <summary>Parses a level name (case-insensitive; <c>info</c>, <c>warn</c> and <c>crit</c> are accepted too). Null when it names none.</summary>
    public static LogLevel? ParseLevel(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "TRACE" or "VERBOSE" => LogLevel.Trace,
        "DEBUG" => LogLevel.Debug,
        "INFORMATION" or "INFO" => LogLevel.Information,
        "WARNING" or "WARN" => LogLevel.Warning,
        "ERROR" => LogLevel.Error,
        "CRITICAL" or "CRIT" or "FATAL" => LogLevel.Critical,
        "NONE" or "OFF" => LogLevel.None,
        _ => null,
    };

    /// <summary>The level from <see cref="LevelVariable"/> when it is set to a known name, otherwise <paramref name="fallback"/>.</summary>
    public static LogLevel ResolveLevel(LogLevel fallback, Func<string, string?>? environment = null) =>
        ParseLevel((environment ?? Environment.GetEnvironmentVariable)(LevelVariable)) ?? fallback;

    /// <summary>The newest log file in <paramref name="folder"/>, or null when there is none.</summary>
    public static string? Newest(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        return new DirectoryInfo(folder).EnumerateFiles(RollingFileSink.FilePrefix + "*.log")
            .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
    }

    /// <summary>The last <paramref name="lines"/> lines of <paramref name="path"/>; empty when it cannot be read.</summary>
    public static string Tail(string? path, int lines = 100)
    {
        if (path is null || lines <= 0) return string.Empty;
        try
        {
            // The app keeps the file open for writing; share it so reading never blocks or fails.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            // Only the end matters, and a day's log can be several megabytes.
            const int MaxRead = 256 * 1024;
            if (stream.Length > MaxRead) stream.Seek(-MaxRead, SeekOrigin.End);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var all = reader.ReadToEnd().Split('\n');
            var start = Math.Max(stream.Length > MaxRead ? 1 : 0, all.Length - lines - 1);
            return string.Join('\n', all[start..]).TrimEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
}
