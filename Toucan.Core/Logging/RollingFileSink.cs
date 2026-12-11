using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Toucan.Core.Plugins;

namespace Toucan.Core.Logging;

/// <summary>
/// Writes log lines to <c>toucan-YYYYMMDD.log</c> in one folder: a new file each day, a numbered file once one reaches
/// <see cref="MaxFileBytes"/>, and files older than <see cref="RetainedDays"/> deleted. Every line is redacted first.
/// Writing never throws: a log that cannot be written is skipped.
/// </summary>
public sealed class RollingFileSink : IDisposable
{
    /// <summary>The start of every log file name; the date and an optional roll number follow.</summary>
    public const string FilePrefix = "toucan-";

    private readonly object _gate = new();
    private readonly TimeProvider _time;
    private StreamWriter? _writer;
    private string? _path;
    private DateOnly _day;
    private bool _disposed;

    /// <param name="folder">Where the files go; created on the first write.</param>
    /// <param name="redact">Masks secrets in each line. Null uses a fresh <see cref="DiagnosticsService"/>'s patterns.</param>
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

    public long MaxFileBytes { get; init; } = 5 * 1024 * 1024;

    public int RetainedDays { get; init; } = 7;

    /// <summary>The file written to most recently, or null before the first write.</summary>
    public string? CurrentPath { get { lock (_gate) return _path; } }

    /// <summary>Writes one entry: a header line, the message, and the exception (with its stack) on the lines after.</summary>
    public void Write(LogLevel level, string category, string message, Exception? exception = null)
    {
        var now = _time.GetLocalNow();
        var text = new StringBuilder()
            .Append(now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture)).Append(' ')
            .Append(LevelName(level)).Append(" [").Append(category).Append("] ").Append(message);
        if (exception is not null) text.AppendLine().Append(exception);

        string redacted;
        try { redacted = Redact(text.ToString()); }
        catch (Exception ex) when (ex is ArgumentException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            // Better a line without the message than a secret in the clear.
            redacted = $"{now:O} {LevelName(level)} [{category}] (message withheld: redaction failed)";
        }

        lock (_gate)
        {
            if (_disposed) return;
            try
            {
                var writer = WriterFor(DateOnly.FromDateTime(now.DateTime), Encoding.UTF8.GetByteCount(redacted) + Environment.NewLine.Length);
                writer.WriteLine(redacted);
                writer.Flush();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Logging must never take the app down. Drop the writer so the next line tries again.
                CloseWriter();
            }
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

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            CloseWriter();
        }
    }

    private StreamWriter WriterFor(DateOnly day, int incoming)
    {
        if (_writer is not null && day == _day && _writer.BaseStream.Length + incoming <= MaxFileBytes) return _writer;

        var newDay = day != _day || _writer is null;
        CloseWriter();
        Directory.CreateDirectory(Folder);
        if (newDay) Prune(day);

        _day = day;
        var stem = FilePrefix + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        // The first file of the day that still has room; a crash or restart continues it instead of starting a new one.
        for (var roll = 0; ; roll++)
        {
            var path = Path.Combine(Folder, roll == 0 ? stem + ".log" : $"{stem}.{roll}.log");
            var info = new FileInfo(path);
            if (info.Exists && info.Length + incoming > MaxFileBytes && roll < 1000) continue;
            var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            _path = path;
            _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return _writer;
        }
    }

    private void Prune(DateOnly today)
    {
        var oldest = today.AddDays(-RetainedDays + 1);
        foreach (var file in Directory.EnumerateFiles(Folder, FilePrefix + "*.log"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.Length < FilePrefix.Length + 8) continue;
            if (!DateOnly.TryParseExact(name.AsSpan(FilePrefix.Length, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
            if (date >= oldest) continue;
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Another process has it open; next start tries again. */ }
        }
    }

    private void CloseWriter()
    {
        try { _writer?.Dispose(); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException) { /* Already gone. */ }
        _writer = null;
    }
}
