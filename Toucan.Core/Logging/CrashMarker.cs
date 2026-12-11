using System.Globalization;

namespace Toucan.Core.Logging;

/// <summary>
/// The record of the last crash, <c>last-crash.txt</c> in the log folder. Written when the app is going down, read and
/// removed on the next start so the user can choose to report it. Nothing is ever sent automatically.
/// </summary>
public static class CrashMarker
{
    public const string FileName = "last-crash.txt";

    /// <summary>The longest crash text kept; deeper stacks are cut.</summary>
    public const int MaxLength = 64 * 1024;

    /// <summary>Writes the crash, redacted. Never throws.</summary>
    public static void Write(string folder, Exception exception, string source, Func<string, string> redact)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(redact);
        try
        {
            var text = redact(string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.Now:O} ({source}){Environment.NewLine}{exception}"));
            if (text.Length > MaxLength) text = text[..MaxLength] + Environment.NewLine + "(cut)";
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, FileName), text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            // The process is already failing; there is nothing better to do.
        }
    }

    /// <summary>Reads and deletes the marker. Null when there was no crash or it cannot be read.</summary>
    public static string? Take(string folder)
    {
        var path = Path.Combine(folder, FileName);
        try
        {
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path);
            File.Delete(path);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
