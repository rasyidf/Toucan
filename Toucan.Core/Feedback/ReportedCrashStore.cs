using System.Text.Json;
using Toucan.Core.Services;

namespace Toucan.Core.Feedback;

/// <summary>What the user did with a crash: reported it, or said not to report it.</summary>
public enum CrashOutcome
{
    Reported,
    Dismissed,
}

/// <summary>One remembered crash: its signature, the app version it happened in, and what the user chose.</summary>
public sealed record ReportedCrash(string Signature, string Version, CrashOutcome Outcome, DateTimeOffset Time);

/// <summary>
/// The crashes this user already reported or dismissed, so the same crash is not asked about again after every
/// restart. Kept per app version: a crash that comes back in a newer version may be a new bug and is asked about again.
/// Stored in <c>reported-crashes.json</c> next to the settings. Reading and writing never throw.
/// </summary>
public sealed class ReportedCrashStore(string? path = null)
{
    /// <summary>The most entries kept; the oldest go first.</summary>
    public const int MaxEntries = 200;

    private static readonly JsonSerializerOptions s_json = new() { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
    private readonly object _gate = new();

    public string Path { get; } = path ?? System.IO.Path.Combine(UserDataFolder.Root, "Toucan", "reported-crashes.json");

    /// <summary>True when this crash in this version has not been reported or dismissed yet.</summary>
    public bool ShouldAsk(string? signature, string version)
    {
        if (string.IsNullOrEmpty(signature)) return true;
        lock (_gate) return !Load().Any(e => e.Signature == signature && e.Version == version);
    }

    /// <summary>The remembered entry for this crash in this version, or null.</summary>
    public ReportedCrash? Find(string? signature, string version)
    {
        if (string.IsNullOrEmpty(signature)) return null;
        lock (_gate) return Load().LastOrDefault(e => e.Signature == signature && e.Version == version);
    }

    /// <summary>Records what the user chose. A later choice for the same crash and version replaces the earlier one.</summary>
    public void Remember(string? signature, string version, CrashOutcome outcome, DateTimeOffset? time = null)
    {
        if (string.IsNullOrEmpty(signature)) return;
        lock (_gate)
        {
            var entries = Load().Where(e => !(e.Signature == signature && e.Version == version)).ToList();
            entries.Add(new ReportedCrash(signature, version, outcome, time ?? DateTimeOffset.Now));
            if (entries.Count > MaxEntries) entries = entries.OrderBy(e => e.Time).Skip(entries.Count - MaxEntries).ToList();
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
                File.WriteAllText(Path, JsonSerializer.Serialize(entries, s_json));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Worst case the user is asked again next time.
            }
        }
    }

    private List<ReportedCrash> Load()
    {
        try
        {
            return File.Exists(Path) ? JsonSerializer.Deserialize<List<ReportedCrash>>(File.ReadAllText(Path), s_json) ?? [] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // A damaged file only means asking again.
            return [];
        }
    }
}
