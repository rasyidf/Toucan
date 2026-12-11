namespace Toucan.Core.Logging;

/// <summary>
/// One time Toucan could not use a file as it was and fell back: set it aside and started from defaults, kept it
/// read-only, or ignored settings it could not read. Most happen on the first start after an update or a downgrade.
/// </summary>
/// <param name="Time">When it happened.</param>
/// <param name="Area">What it concerns, for people: "Settings", "Accounts", "Translation memory".</param>
/// <param name="Message">What happened and what Toucan does instead.</param>
/// <param name="KeptAs">Where the old file was kept, when it was set aside.</param>
/// <param name="Error">The exception that caused it, when there was one.</param>
public sealed record Fallback(DateTimeOffset Time, string Area, string Message, string? KeptAs = null, Exception? Error = null)
{
    /// <summary>One line for logs, notices and reports: "Settings: … (kept as settings.json.corrupt-…)".</summary>
    public override string ToString() =>
        KeptAs is null ? $"{Area}: {Message}" : $"{Area}: {Message} (kept as {System.IO.Path.GetFileName(KeptAs)})";
}

/// <summary>Carries a fallback to <see cref="Fallbacks.Recorded"/>.</summary>
public sealed class FallbackEventArgs(Fallback fallback) : EventArgs
{
    /// <summary>The fallback just recorded.</summary>
    public Fallback Fallback { get; } = fallback;
}

/// <summary>
/// The fallbacks of this run, so they are logged, announced once and included in feedback reports. Code that falls
/// back calls <see cref="Record"/>; the host logs <see cref="Recorded"/> and shows <see cref="TakeUnannounced"/>.
/// Recording works before logging has started: the desktop app logs what was recorded earlier when its log opens.
/// </summary>
public sealed class Fallbacks
{
    /// <summary>The most fallbacks kept for one run; later ones are still raised and logged.</summary>
    public const int MaxKept = 50;

    private readonly object _gate = new();
    private readonly List<Fallback> _all = [];
    private int _announced;

    /// <summary>The fallbacks of this process.</summary>
    public static Fallbacks Shared { get; } = new();

    /// <summary>Raised for each fallback, on the thread that recorded it.</summary>
    public event EventHandler<FallbackEventArgs>? Recorded;

    /// <summary>Records a fallback and raises <see cref="Recorded"/>. Never throws.</summary>
    public Fallback Record(string area, string message, string? keptAs = null, Exception? error = null)
    {
        var fallback = new Fallback(DateTimeOffset.Now, area, message, keptAs, error);
        lock (_gate)
        {
            if (_all.Count < MaxKept) _all.Add(fallback);
        }
        try { Recorded?.Invoke(this, new FallbackEventArgs(fallback)); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
        {
            // A logger that fails must not turn a recovered failure into a new one.
        }
        return fallback;
    }

    /// <summary>Every fallback recorded so far in this run.</summary>
    public IReadOnlyList<Fallback> All
    {
        get { lock (_gate) return [.. _all]; }
    }

    /// <summary>The fallbacks not handed out by an earlier call, for a notice that lists each once.</summary>
    public IReadOnlyList<Fallback> TakeUnannounced()
    {
        lock (_gate)
        {
            var fresh = _all.Skip(_announced).ToList();
            _announced = _all.Count;
            return fresh;
        }
    }
}
