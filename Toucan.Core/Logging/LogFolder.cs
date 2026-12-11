using System.Globalization;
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

    /// <summary>Toucan's log files in <paramref name="folder"/>, oldest first (by day, then roll number). Other files are ignored.</summary>
    public static IReadOnlyList<LogFile> Files(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        var files = new List<LogFile>();
        try
        {
            foreach (var info in new DirectoryInfo(folder).EnumerateFiles(RollingFileSink.FilePrefix + "*.log"))
            {
                // toucan-YYYYMMDD.log or toucan-YYYYMMDD.N.log
                var name = Path.GetFileNameWithoutExtension(info.Name).AsSpan(RollingFileSink.FilePrefix.Length);
                if (name.Length < 8 || !DateOnly.TryParseExact(name[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
                var roll = 0;
                if (name.Length > 8 && (name[8] != '.' || !int.TryParse(name[9..], NumberStyles.None, CultureInfo.InvariantCulture, out roll))) continue;
                files.Add(new LogFile(info.FullName, date, roll, info.Length));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A folder being deleted or locked: whatever was listed so far.
        }
        return [.. files.OrderBy(f => f.Date).ThenBy(f => f.Roll)];
    }

    /// <summary>The file name for a day and roll number: <c>toucan-20261211.log</c>, then <c>toucan-20261211.1.log</c>.</summary>
    public static string FileName(DateOnly day, int roll)
    {
        var stem = RollingFileSink.FilePrefix + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        return roll == 0 ? stem + ".log" : string.Create(CultureInfo.InvariantCulture, $"{stem}.{roll}.log");
    }

    /// <summary>The newest log file in <paramref name="folder"/>, or null when there is none.</summary>
    public static string? Newest(string folder) => Files(folder).LastOrDefault()?.Path;

    /// <summary>
    /// The last <paramref name="lines"/> lines of the log, across files: right after a roll the newest file holds only a
    /// few lines, so the end of the one before is read too. At most four files are read.
    /// </summary>
    public static string Recent(string folder, int lines = 100)
    {
        var parts = new List<string>();
        var needed = lines;
        foreach (var file in Files(folder).Reverse().Take(4))
        {
            if (needed <= 0) break;
            var tail = Tail(file.Path, needed);
            if (tail.Length == 0) continue;
            parts.Insert(0, tail);
            needed -= tail.Split('\n').Length;
        }
        return string.Join('\n', parts);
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

/// <summary>One of Toucan's log files: its day, roll number (0 for the day's first) and size when listed.</summary>
public sealed record LogFile(string Path, DateOnly Date, int Roll, long Length);
