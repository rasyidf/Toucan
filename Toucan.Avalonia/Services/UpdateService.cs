using Toucan.Core.Options;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Toucan.Core.Updates;

namespace Toucan.Avalonia.Services;

/// <summary>Result of an update check. <see cref="Failed"/> means the check itself did not work (offline, rate limited).</summary>
public sealed record UpdateCheckResult(bool Failed, bool IsNewer, string? Version, Uri? Url, bool IsPreview);

/// <summary>One published release of Toucan: its version, page and notes (the version's CHANGELOG section).</summary>
public sealed record Release(ReleaseVersion Version, bool IsPreview, Uri Url, string Notes);

/// <summary>A newer release whose notes mention a crash signature or issue: the first version with the fix.</summary>
/// <param name="Version">The release, e.g. "1.0.2".</param>
/// <param name="Url">Its release page.</param>
/// <param name="Line">The line of its notes that mentions the problem, without Markdown.</param>
public sealed record ReleaseFix(string Version, Uri Url, string Line);

/// <summary>The last update check of this run, for the log and feedback reports.</summary>
public sealed record UpdateCheckRecord(DateTimeOffset Time, string Channel, string Current, UpdateCheckResult Result, string? Problem)
{
    /// <summary>"2026-12-11 09:00 UTC (Stable): 1.0.1 available" or "… failed: …".</summary>
    public override string ToString()
    {
        var when = $"{Time.UtcDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)} UTC ({Channel})";
        return Result switch
        {
            { Failed: true } => $"{when}: failed: {Problem ?? "unknown"}",
            { IsNewer: true } => $"{when}: {Result.Version} available, running {Current}",
            { Version: null } => $"{when}: no releases found",
            _ => $"{when}: up to date ({Current}; newest {Result.Version})",
        };
    }
}

/// <summary>
/// Reads Toucan's GitHub releases, once per run unless refreshed, for the update check and for finding a release that
/// fixes a crash. Failures are logged and answered with null; nothing here downloads or installs anything.
/// </summary>
public sealed class ReleaseFeed
{
    private const string Api = "https://api.github.com/repos/rasyidf/Toucan/releases?per_page=30";
    private static readonly TimeSpan s_keep = TimeSpan.FromMinutes(30);
    private readonly HttpClient _http;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private (DateTimeOffset At, IReadOnlyList<Release> Releases)? _cache;

    /// <summary>A feed over <paramref name="http"/> (GitHub when null); tests pass a client with a fake handler.</summary>
    public ReleaseFeed(HttpClient? http = null, TimeProvider? time = null)
    {
        _http = http ?? Create();
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The app's feed, shared by the update check and crash prompts.</summary>
    public static ReleaseFeed Shared { get; } = new();

    /// <summary>Why the last fetch failed, or null after a fetch that worked.</summary>
    public string? LastProblem { get; private set; }

    private static HttpClient Create()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Toucan", "update-check"));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return http;
    }

    /// <summary>The published releases, newest first as GitHub lists them; null when they could not be read.</summary>
    /// <param name="refresh">Ask GitHub again even when this run already has the list.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<Release>?> GetAsync(bool refresh = false, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!refresh && _cache is { } cached && _time.GetUtcNow() - cached.At < s_keep) return cached.Releases;
            using var stream = await _http.GetStreamAsync(new Uri(Api), ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var releases = UpdateService.ParseReleases(doc.RootElement);
            _cache = (_time.GetUtcNow(), releases);
            LastProblem = null;
            return releases;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            LastProblem = e is TaskCanceledException && !ct.IsCancellationRequested ? "timed out" : e.Message;
            ErrorReporter.LogOnly.Note(e, "Reading Toucan's releases from GitHub failed");
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }
}

/// <summary>Checks for newer releases and stages explicitly requested, verified update downloads.</summary>
public static class UpdateService
{
    /// <summary>The releases page, opened when no release page is known.</summary>
    public const string ReleasesUrl = "https://github.com/rasyidf/Toucan/releases";

    /// <summary>The running version with its pre-release label (1.0.0-rc.1), from the app's informational version.</summary>
    public static string CurrentVersion { get; } =
        typeof(UpdateService).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0]
        ?? typeof(UpdateService).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>The page of the release for <paramref name="version"/>, where its notes are.</summary>
    public static Uri ReleaseNotesUrl(string version) => new($"{ReleasesUrl}/tag/v{version.TrimStart('v', 'V')}");

    /// <summary>Stages an explicitly selected package after checking its signed manifest and SHA-256.</summary>
    public static Task DownloadAsync(HttpClient http, Release release, string package, string destination, CancellationToken ct = default)
    {
        if (!ReleaseVersion.TryParse(CurrentVersion, out var current))
            throw new InvalidOperationException("Cannot verify the running update version.");
        return UpdateDownload.DownloadAsync(http, current, release.Version, package, destination, ct);
    }

    /// <summary>The last update check of this run, or null before the first.</summary>
    public static UpdateCheckRecord? LastCheck { get; private set; }

    /// <summary>Checks <paramref name="channel"/> ("Stable" or "Preview") against <paramref name="current"/>, and logs the outcome.</summary>
    public static Task<UpdateCheckResult> CheckAsync(string channel, string current, CancellationToken ct = default) =>
        CheckAsync(channel, current, ReleaseFeed.Shared, ct);

    /// <summary>Checks <paramref name="channel"/> against <paramref name="current"/> using <paramref name="feed"/>, and logs the outcome.</summary>
    public static async Task<UpdateCheckResult> CheckAsync(string channel, string current, ReleaseFeed feed, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(feed);
        var releases = await feed.GetAsync(refresh: true, ct).ConfigureAwait(false);
        var result = releases is null
            ? new UpdateCheckResult(true, false, null, null, false)
            : Pick(releases, IsPreview(channel), current);
        LastCheck = new UpdateCheckRecord(DateTimeOffset.UtcNow, channel, current, result, releases is null ? feed.LastProblem : null);
        if (!result.Failed) AppLogging.Info("Toucan.Update", $"Update check {LastCheck}");
        return result;
    }

    /// <summary>
    /// The channel an update check uses: the one the user chose, or Preview while running a pre-release (a version with a
    /// label, such as 1.0.0-rc.2) and no channel was chosen (APP-07).
    /// </summary>
    public static string EffectiveChannel(AppOptions options, string current)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !options.UpdateChannelChosen && current.Contains('-', StringComparison.Ordinal) ? "Preview" : options.UpdateChannel;
    }

    /// <summary>True for the channel that includes pre-releases.</summary>
    public static bool IsPreview(string? channel) => string.Equals(channel, "Preview", StringComparison.OrdinalIgnoreCase);

    /// <summary>Picks from a GitHub response; see <see cref="Pick(IEnumerable{Release}, bool, string)"/>. Public for tests.</summary>
    public static UpdateCheckResult Pick(JsonElement releases, bool includePreview, string current) => Pick(ParseReleases(releases), includePreview, current);

    /// <summary>
    /// Chooses the newest eligible release. Pre-release labels count: 1.0.0 is newer than 1.0.0-rc.2, which is newer
    /// than 1.0.0-rc.1.
    /// </summary>
    public static UpdateCheckResult Pick(IEnumerable<Release> releases, bool includePreview, string current)
    {
        ArgumentNullException.ThrowIfNull(releases);
        if (!ReleaseVersion.TryParse(current, out var running)) running = new(new Version(0, 0, 0), null);
        var best = releases.Where(r => includePreview || !r.IsPreview).OrderByDescending(r => r.Version).FirstOrDefault();
        return best is null
            ? new UpdateCheckResult(false, false, null, null, false)
            : new UpdateCheckResult(false, best.Version.CompareTo(running) > 0, best.Version.ToString(), best.Url, best.IsPreview);
    }

    /// <summary>The published releases in a GitHub response: drafts and tags that are not versions are left out.</summary>
    public static IReadOnlyList<Release> ParseReleases(JsonElement releases)
    {
        var list = new List<Release>();
        if (releases.ValueKind != JsonValueKind.Array) return list;
        foreach (var release in releases.EnumerateArray())
        {
            if (release.ValueKind != JsonValueKind.Object) continue;
            if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            var tag = release.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            if (!ReleaseVersion.TryParse(tag, out var version)) continue;
            var isPre = release.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True;
            var url = release.TryGetProperty("html_url", out var u) && u.ValueKind == JsonValueKind.String
                && Uri.TryCreate(u.GetString(), UriKind.Absolute, out var uri) ? uri : new Uri(ReleasesUrl);
            var notes = release.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
            list.Add(new Release(version, isPre, url, notes));
        }
        return list;
    }

    /// <summary>
    /// The first release newer than <paramref name="current"/> whose notes mention <paramref name="signature"/>
    /// (crash-3f9a2b) or issue <paramref name="issue"/> (#123), so the user can update instead of reporting it again.
    /// Pre-releases count only on the Preview channel. Null when no newer release mentions it.
    /// </summary>
    public static ReleaseFix? FindFix(IEnumerable<Release> releases, string current, bool includePreview, string? signature, int? issue)
    {
        ArgumentNullException.ThrowIfNull(releases);
        if (string.IsNullOrWhiteSpace(signature) && issue is null) return null;
        if (!ReleaseVersion.TryParse(current, out var running)) return null;
        var patterns = new List<Regex>();
        if (!string.IsNullOrWhiteSpace(signature)) patterns.Add(new Regex($@"(?<![\w-]){Regex.Escape(signature.Trim())}(?![\w-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        if (issue is { } number) patterns.Add(new Regex($@"(?<![\w/&])#{number}(?!\d)", RegexOptions.CultureInvariant));
        foreach (var release in releases.Where(r => r.Version.CompareTo(running) > 0 && (includePreview || !r.IsPreview)).OrderBy(r => r.Version))
        {
            var line = release.Notes.Split('\n').FirstOrDefault(l => patterns.Exists(p => p.IsMatch(l)));
            if (line is not null) return new ReleaseFix(release.Version.ToString(), release.Url, Plain(line));
        }
        return null;
    }

    /// <summary>A notes line without list markers, emphasis or link targets, at most 240 characters.</summary>
    private static string Plain(string line)
    {
        var text = Regex.Replace(line.Trim(), @"^[-*+]\s+", "", RegexOptions.None, TimeSpan.FromSeconds(1));
        text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1", RegexOptions.None, TimeSpan.FromSeconds(1));
        text = text.Replace("**", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal);
        return text.Length <= 240 ? text : text[..239] + "…";
    }

    /// <summary>"v0.24.0", "0.24" or "v0.24.0-preview.1" → 0.24.0 (a suffix after '-' or '+' is ignored).</summary>
    public static bool TryParseTag(string? tag, out Version version)
    {
        version = new Version();
        if (string.IsNullOrWhiteSpace(tag)) return false;
        var core = tag.Trim().TrimStart('v', 'V').Split('-', '+')[0];
        return Version.TryParse(core, out var parsed) && (version = parsed) is not null;
    }
}
