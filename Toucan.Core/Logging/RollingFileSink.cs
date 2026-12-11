using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Toucan.Core.Plugins;

namespace Toucan.Core.Logging;

/// <summary>
/// Writes log lines to <c>toucan-YYYYMMDD.log</c> in one folder, bounded for an app that runs for weeks:
/// a new file each day, a numbered file (<c>toucan-YYYYMMDD.N.log</c>) once one is full, and the oldest files deleted
/// once the folder passes <see cref="MaxTotalBytes"/> or they are older than <see cref="RetainedDays"/>.
/// Every entry is redacted, cut at <see cref="MaxEntryLength"/> characters, and an entry repeated within
/// <see cref="RepeatWindow"/> is counted instead of written again. Writing never throws: a log that cannot be written is skipped.
/// </summary>
public sealed class RollingFileSink : IDisposable
{
    /// <summary>The start of every log file name; the date and an optional roll number follow.</summary>
    public const string FilePrefix = "toucan-";

    /// <summary>The default for <see cref="MaxTotalBytes"/>, in megabytes.</summary>
    public const int DefaultTotalMegabytes = 20;

    /// <summary>The smallest and largest folder limit the settings accept, in megabytes.</summary>
    public const int MinTotalMegabytes = 5, MaxTotalMegabytes = 1000;

    /// <summary>How many different entries are tracked for repeats; the oldest is let go past this.</summary>
    private const int TrackedRepeats = 32;

    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private readonly Dictionary<string, Repeat> _repeats = new(StringComparer.Ordinal);
    private StreamWriter? _writer;
    private string? _path;
    private DateOnly _day;
    private long _maxTotalBytes = DefaultTotalMegabytes * 1024L * 1024;
    private bool _disposed;

    /// <param name="folder">Where the files go; created on the first write.</param>
    /// <param name="redact">Masks secrets in each line. Null uses a fresh <see cref="DiagnosticsService"/>'s patterns.</param>
    /// <param name="time">The clock; tests pass their own.</param>
    public RollingFileSink(string folder, Func<string, string>? redact = null, TimeProvider? time = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        Folder = folder;
        Redact = redact ?? new DiagnosticsService().Redact;
        _time = time ?? TimeProvider.System;
    }

    public string Folder { get; }

    /// <summary>The redactor. The host replaces it once its own diagnostics service exists, so secrets registered later are masked too.</summary>
    public Func<string, string> Redact { get; set; }

    /// <summary>The most one file holds; the effective size is also at most a quarter of <see cref="MaxTotalBytes"/>.</summary>
    public long MaxFileBytes { get; init; } = 5 * 1024 * 1024;

    /// <summary>
    /// The most the folder's log files hold together (Settings → Integration → Log folder limit). Past it, the oldest
    /// files are deleted, even today's. Lowering it takes effect at once.
    /// </summary>
    public long MaxTotalBytes
    {
        get { lock (_gate) return _maxTotalBytes; }
        set
        {
            lock (_gate)
            {
                _maxTotalBytes = Math.Max(1, value);
                if (!_disposed && Directory.Exists(Folder)) EnforceTotal();
            }
        }
    }

    public int RetainedDays { get; init; } = 7;

    /// <summary>Longer entries are cut, with a note saying how much: one huge exception or payload cannot fill a file.</summary>
    public int MaxEntryLength { get; init; } = 64 * 1024;

    /// <summary>An entry identical to one written less than this long ago is counted, and reported in one line later.</summary>
    public TimeSpan RepeatWindow { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>The file written to most recently, or null before the first write.</summary>
    public string? CurrentPath { get { lock (_gate) return _path; } }

    /// <summary>One file's size limit: <see cref="MaxFileBytes"/>, but at most a quarter of the folder, so a few files fit.</summary>
    private long FileLimit => Math.Max(1, Math.Min(MaxFileBytes, _maxTotalBytes / 4));

    /// <summary>Writes one entry: a header line, the message, and the exception (with its stack) on the lines after.</summary>
    public void Write(LogLevel level, string category, string message, Exception? exception = null)
    {
        var now = _time.GetLocalNow();
        var body = new StringBuilder().Append(LevelName(level)).Append(" [").Append(category).Append("] ").Append(message);
        if (exception is not null) body.AppendLine().Append(exception);

        string redacted;
        try { redacted = Redact(body.ToString()); }
        catch (Exception ex) when (ex is ArgumentException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            // Better a line without the message than a secret in the clear.
            redacted = $"{LevelName(level)} [{category}] (message withheld: redaction failed)";
        }
        if (redacted.Length > MaxEntryLength)
            redacted = string.Create(CultureInfo.InvariantCulture, $"{redacted.AsSpan(0, MaxEntryLength)}\n… (entry cut: {redacted.Length - MaxEntryLength} more characters)");

        lock (_gate)
        {
            if (_disposed) return;
            ReportEndedRepeats(now);
            if (_repeats.TryGetValue(redacted, out var repeat))
            {
                // Still inside the window: count it instead of writing the same entry again.
                if (now - repeat.Since < RepeatWindow) { repeat.Count++; return; }
                ReportRepeat(redacted, repeat, now);
            }
            Append(now, redacted);
            Track(redacted, now);
        }
    }

    /// <summary>The fixed-width level label used in the files.</summary>
    public static string LevelName(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Information => "INFO ",
        LogLevel.Warning => "WARN ",
        LogLevel.Error => "ERROR",
        LogLevel.Critical => "CRIT ",
        _ => "NONE ",
    };

    /// <summary>Writes the repeat counts still pending, then closes the file.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            var now = _time.GetLocalNow();
            foreach (var (entry, repeat) in _repeats.ToList()) ReportRepeat(entry, repeat, now);
            _disposed = true;
            CloseWriter();
        }
    }

    private void Append(DateTimeOffset now, string entry)
    {
        var line = now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture) + " " + entry;
        try
        {
            var writer = WriterFor(DateOnly.FromDateTime(now.DateTime), Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length);
            writer.WriteLine(line);
            writer.Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Logging must never take the app down. Drop the writer so the next line tries again.
            CloseWriter();
        }
    }

    private void Track(string entry, DateTimeOffset now)
    {
        _repeats[entry] = new Repeat(now);
        if (_repeats.Count <= TrackedRepeats) return;
        var oldest = _repeats.MinBy(p => p.Value.Since);
        ReportRepeat(oldest.Key, oldest.Value, now);
    }

    /// <summary>Repeats whose window has passed: their count is written now, so a storm that stopped is still reported.</summary>
    private void ReportEndedRepeats(DateTimeOffset now)
    {
        foreach (var (entry, repeat) in _repeats.Where(p => now - p.Value.Since >= RepeatWindow).ToList()) ReportRepeat(entry, repeat, now);
    }

    private void ReportRepeat(string entry, Repeat repeat, DateTimeOffset now)
    {
        _repeats.Remove(entry);
        if (repeat.Count == 0) return;
        // "ERROR [Category] message" → keep the level and category, then say what repeated.
        var header = entry.Split('\n', 2)[0];
        var split = header.IndexOf("] ", StringComparison.Ordinal);
        var prefix = split < 0 ? string.Empty : header[..(split + 2)];
        var message = split < 0 ? header : header[(split + 2)..];
        if (message.Length > 200) message = message[..200] + "…";
        Append(now, string.Create(CultureInfo.InvariantCulture,
            $"{prefix}(repeated {repeat.Count} more {(repeat.Count == 1 ? "time" : "times")} since {repeat.Since:HH:mm:ss}) {message}"));
    }

    private StreamWriter WriterFor(DateOnly day, int incoming)
    {
        if (_writer is not null && day == _day && _writer.BaseStream.Length + incoming <= FileLimit) return _writer;

        var newDay = day != _day || _writer is null;
        CloseWriter();
        Directory.CreateDirectory(Folder);
        if (newDay) PruneOldDays(day);

        _day = day;
        // Continue the day's highest-numbered file while it has room (a restart picks up where it was), else start the
        // next number. Never back to a lower number: the oldest files of the day may have been deleted for space.
        var last = LogFolder.Files(Folder).LastOrDefault(f => f.Date == day);
        var roll = last is null ? 0 : last.Length + incoming <= FileLimit ? last.Roll : last.Roll + 1;
        var path = Path.Combine(Folder, LogFolder.FileName(day, roll));
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _path = path;
        _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        EnforceTotal();
        return _writer;
    }

    private void PruneOldDays(DateOnly today)
    {
        var oldest = today.AddDays(-RetainedDays + 1);
        foreach (var file in LogFolder.Files(Folder).Where(f => f.Date < oldest)) TryDelete(file.Path);
    }

    /// <summary>
    /// Deletes the oldest files until the folder, with the open file grown to its limit, fits in <see cref="MaxTotalBytes"/>.
    /// The open file is never deleted.
    /// </summary>
    private void EnforceTotal()
    {
        var files = LogFolder.Files(Folder);
        var current = files.FirstOrDefault(f => string.Equals(f.Path, _path, StringComparison.Ordinal));
        var total = files.Sum(f => f.Length) + (current is null ? 0 : Math.Max(0, FileLimit - current.Length));
        foreach (var file in files)
        {
            if (total <= _maxTotalBytes) break;
            if (ReferenceEquals(file, current)) continue;
            if (TryDelete(file.Path)) total -= file.Length;
        }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another process has it open; a later roll or start tries again.
            return false;
        }
    }

    private void CloseWriter()
    {
        try { _writer?.Dispose(); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { /* Already gone. */ }
        _writer = null;
    }

    /// <summary>An entry being counted: when it was last written in full, and how often it came again since.</summary>
    private sealed class Repeat(DateTimeOffset since)
    {
        public DateTimeOffset Since { get; } = since;
        public int Count { get; set; }
    }
}
