namespace Toucan.Core.Updates;

/// <summary>A release version with its optional pre-release label, ordered as semantic versions are.</summary>
public readonly record struct ReleaseVersion(Version Core, string? Label) : IComparable<ReleaseVersion>
{
    public static bool TryParse(string? text, out ReleaseVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var trimmed = text.Trim().TrimStart('v', 'V').Split('+')[0];
        var dash = trimmed.IndexOf('-', StringComparison.Ordinal);
        var core = dash < 0 ? trimmed : trimmed[..dash];
        if (!Version.TryParse(core, out var parsed)) return false;
        version = new(new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0)), dash < 0 ? null : trimmed[(dash + 1)..]);
        return true;
    }

    public int CompareTo(ReleaseVersion other)
    {
        var core = Core.CompareTo(other.Core);
        if (core != 0) return core;
        if (Label == other.Label) return 0;
        if (Label is null) return 1;
        if (other.Label is null) return -1;
        var mine = Label.Split('.');
        var theirs = other.Label.Split('.');
        for (var i = 0; i < Math.Min(mine.Length, theirs.Length); i++)
        {
            var a = int.TryParse(mine[i], out var na); var b = int.TryParse(theirs[i], out var nb);
            var order = a && b ? na.CompareTo(nb) : a ? -1 : b ? 1 : string.CompareOrdinal(mine[i], theirs[i]);
            if (order != 0) return order;
        }
        return mine.Length.CompareTo(theirs.Length);
    }

    public override string ToString() => Label is null ? Core.ToString(3) : $"{Core.ToString(3)}-{Label}";

    public static bool operator <(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) < 0;
    public static bool operator <=(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) <= 0;
    public static bool operator >(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) > 0;
    public static bool operator >=(ReleaseVersion left, ReleaseVersion right) => left.CompareTo(right) >= 0;
}
