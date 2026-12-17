using System.Text.Json;
using Toucan.Core.Services;

namespace Toucan.Core.Updates;

/// <summary>A version of Toucan that ran on this machine, and when it first started.</summary>
public sealed record VersionRun(string Version, DateTimeOffset FirstStarted,
    [property: System.Text.Json.Serialization.JsonPropertyName("how")] string? How = null);

/// <summary>How the running version relates to the one that ran before it.</summary>
public enum VersionChangeKind
{
    /// <summary>No earlier version is recorded: a new install, or the history was lost.</summary>
    FirstRun,
    /// <summary>The same version as last time.</summary>
    Same,
    /// <summary>A newer version than last time.</summary>
    Upgrade,
    /// <summary>An older version than last time.</summary>
    Downgrade,
}

/// <summary>What changed since the previous start.</summary>
/// <param name="Kind">Upgrade, downgrade, same or first run.</param>
/// <param name="Previous">The version that ran before, or null on a first run.</param>
/// <param name="Current">The running version.</param>
public sealed record VersionChange(VersionChangeKind Kind, string? Previous, string Current)
{
    /// <summary>True on the first start of a version that differs from the previous one.</summary>
    public bool IsNew => Kind is VersionChangeKind.Upgrade or VersionChangeKind.Downgrade;
}

/// <summary>
/// The versions of Toucan that ran on this machine, newest last, in <c>version-history.json</c> next to the settings.
/// The first start of each version is recorded, so a problem that starts after an update can be traced to it.
/// Reading and writing never throw; a damaged file is set aside and the history starts again.
/// </summary>
public sealed class VersionHistory(string? path = null)
{
    /// <summary>The most versions kept; the oldest go first.</summary>
    public const int MaxEntries = 20;

    private static readonly JsonSerializerOptions s_json = new() { WriteIndented = true };
    private readonly object _gate = new();

    /// <summary>The history file.</summary>
    public string Path { get; } = path ?? System.IO.Path.Combine(UserDataFolder.Root, "Toucan", "version-history.json");

    /// <summary>Records that <paramref name="current"/> started, and says how it differs from the last version that ran.</summary>
    public VersionChange Record(string current, DateTimeOffset now, bool updated = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(current);
        lock (_gate)
        {
            var runs = Load();
            var previous = runs.Count == 0 ? null : runs[^1].Version;
            var kind = previous is null ? VersionChangeKind.FirstRun : Compare(current, previous) switch
            {
                > 0 => VersionChangeKind.Upgrade,
                < 0 => VersionChangeKind.Downgrade,
                _ => VersionChangeKind.Same,
            };
            if (kind != VersionChangeKind.Same)
            {
                runs.Add(new VersionRun(current, now, updated ? "updater" : "manual"));
                if (runs.Count > MaxEntries) runs.RemoveRange(0, runs.Count - MaxEntries);
                Save(runs);
            }
            return new VersionChange(kind, previous, current);
        }
    }

    /// <summary>The recorded versions, oldest first.</summary>
    public IReadOnlyList<VersionRun> Runs
    {
        get { lock (_gate) return Load(); }
    }

    /// <summary>Lines for a feedback report: the running version's first start and the versions before it, newest first.</summary>
    public IReadOnlyList<string> Describe(int count = 5) =>
        [.. Runs.Reverse().Take(count).Select(r => $"{r.Version} first started {r.FirstStarted.UtcDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)} UTC")];

    /// <summary>Orders two version strings; ones that do not parse compare as equal.</summary>
    private static int Compare(string a, string b) =>
        ReleaseVersion.TryParse(a, out var x) && ReleaseVersion.TryParse(b, out var y) ? x.CompareTo(y) : 0;

    private List<VersionRun> Load()
    {
        if (!File.Exists(Path)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<VersionRun>>(File.ReadAllText(Path), s_json)?.Where(r => !string.IsNullOrWhiteSpace(r.Version)).ToList() ?? [];
        }
        catch (JsonException ex)
        {
            CorruptFile.SetAside(Path, "Version history", "could not be read; the history starts again", ex);
            return [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logging.Fallbacks.Shared.Record("Version history", $"{System.IO.Path.GetFileName(Path)} could not be read: {ex.Message}", error: ex);
            return [];
        }
    }

    private void Save(List<VersionRun> runs)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
            AtomicFile.WriteAllText(Path, JsonSerializer.Serialize(runs, s_json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logging.Fallbacks.Shared.Record("Version history", $"{System.IO.Path.GetFileName(Path)} could not be saved: {ex.Message}", error: ex);
        }
    }
}
