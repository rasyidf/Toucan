using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Toucan.Core.Feedback;

/// <summary>An issue on GitHub that already reports a crash signature.</summary>
public sealed record KnownIssue(int Number, string Title, Uri Url, bool IsOpen);

/// <summary>
/// Asks GitHub's public issue search whether a crash signature is already reported, so the user can add to that issue
/// instead of filing a duplicate. Only the signature is sent. Any failure (offline, rate limited) means "not found":
/// the user can still file a new issue.
/// </summary>
public sealed class KnownIssueLookup(HttpClient? http = null)
{
    private const string SearchApi = "https://api.github.com/search/issues";
    private const string Repository = "rasyidf/Toucan";

    private static readonly Lazy<HttpClient> s_http = new(() =>
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Toucan", "crash-lookup"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    });

    private readonly HttpClient _http = http ?? s_http.Value;

    /// <summary>The earliest open issue with the signature, else the most recent closed one; null when there is none or the search failed.</summary>
    public async Task<KnownIssue?> FindAsync(string signature, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(signature) || !signature.StartsWith(CrashSignature.Prefix, StringComparison.Ordinal)) return null;
        var query = Uri.EscapeDataString($"repo:{Repository} is:issue \"{signature}\"");
        var url = string.Create(CultureInfo.InvariantCulture, $"{SearchApi}?q={query}&sort=created&order=asc&per_page=10");
        try
        {
            using var stream = await _http.GetStreamAsync(new Uri(url), ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            return Pick(doc.RootElement, signature);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Chooses from a search response. GitHub's search is fuzzy, so the signature must appear in the title or body. Public for tests.</summary>
    public static KnownIssue? Pick(JsonElement response, string signature)
    {
        if (!response.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return null;
        KnownIssue? closed = null;
        foreach (var item in items.EnumerateArray())
        {
            // Pull requests come back from the issues search too.
            if (item.TryGetProperty("pull_request", out _)) continue;
            var title = item.TryGetProperty("title", out var t) ? t.GetString() ?? string.Empty : string.Empty;
            var body = item.TryGetProperty("body", out var b) ? b.GetString() ?? string.Empty : string.Empty;
            if (!title.Contains(signature, StringComparison.Ordinal) && !body.Contains(signature, StringComparison.Ordinal)) continue;
            if (!item.TryGetProperty("number", out var n) || !n.TryGetInt32(out var number)) continue;
            if (!item.TryGetProperty("html_url", out var u) || !Uri.TryCreate(u.GetString(), UriKind.Absolute, out var uri)) continue;
            var open = item.TryGetProperty("state", out var s) && s.GetString() == "open";
            var issue = new KnownIssue(number, title, uri, open);
            if (open) return issue;
            // Oldest first, so the last closed match is the most recent one.
            closed = issue;
        }
        return closed;
    }
}
