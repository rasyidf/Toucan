using Toucan.Core.Logging;

namespace Toucan.Core.Services;

/// <summary>
/// Sets aside a file Toucan cannot read, as <c>&lt;name&gt;.corrupt-&lt;time&gt;</c> next to it, so the file written next
/// does not replace it without a trace. Each set-aside is recorded in <see cref="Fallbacks"/>.
/// </summary>
public static class CorruptFile
{
    /// <summary>Moves <paramref name="path"/> aside and records it. Returns where it went, or null when it could not be moved.</summary>
    /// <param name="path">The unreadable file.</param>
    /// <param name="area">What the file holds, for people: "Settings", "Accounts".</param>
    /// <param name="message">What Toucan does instead, such as "could not be read; starting from the defaults".</param>
    /// <param name="error">Why it could not be read.</param>
    /// <param name="now">The time in the new name; the current UTC time when omitted.</param>
    /// <param name="fallbacks">Where to record it; <see cref="Fallbacks.Shared"/> when omitted.</param>
    public static string? SetAside(string path, string area, string message, Exception? error = null, DateTimeOffset? now = null, Fallbacks? fallbacks = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        var log = fallbacks ?? Fallbacks.Shared;
        var aside = $"{path}.corrupt-{(now ?? DateTimeOffset.UtcNow).UtcDateTime.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture)}";
        if (File.Exists(aside)) aside += "-" + Guid.NewGuid().ToString("N")[..6];
        try
        {
            File.Move(path, aside);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Record(area, $"{Path.GetFileName(path)} {message}, and could not be set aside: {ex.Message}", error: error ?? ex);
            return null;
        }
        log.Record(area, $"{Path.GetFileName(path)} {message}", aside, error);
        return aside;
    }
}
