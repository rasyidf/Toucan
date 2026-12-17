using System.Security.Cryptography;
using System.Text;

namespace Toucan.Core.Updates;

/// <summary>Downloads an official release package and stages it only after authentication and checksum verification.</summary>
public static class UpdateDownload
{
    private static readonly HttpClient s_http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, CheckCertificateRevocationList = true })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    public static Task<byte[]> DownloadAsync(ReleaseVersion current, ReleaseVersion target, string package,
        string destination, IProgress<(long Bytes, long? Total)>? progress = null, CancellationToken ct = default) =>
        DownloadAsync(s_http, current, target, package, destination, null, TimeSpan.FromSeconds(60), progress, ct);

    internal static async Task<byte[]> DownloadAsync(HttpClient http, ReleaseVersion current, ReleaseVersion target,
        string package, string destination, ECDsa? key, TimeSpan idle, IProgress<(long Bytes, long? Total)>? progress, CancellationToken ct)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            return await StageAsync(http, current, target, package, destination, key, idle, progress, timer).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested && timer.IsCancellationRequested)
        {
            throw new TimeoutException("The update server stopped sending data.", ex);
        }
    }

    private static async Task<byte[]> StageAsync(HttpClient http, ReleaseVersion current, ReleaseVersion target,
        string package, string destination, ECDsa? key, TimeSpan idle, IProgress<(long Bytes, long? Total)>? progress,
        CancellationTokenSource timer)
    {
        var ct = timer.Token;
        if (target <= current)
            throw new InvalidOperationException("The update must be newer than the running version.");

        var version = target.ToString();
        if (!VersionForDownload(version) || !IsSupportedPackage(package, version))
            throw new ArgumentException("The package is not an update asset for the requested version.", nameof(package));

        var release = new Uri($"https://github.com/rasyidf/Toucan/releases/download/v{version}/");
        async Task<byte[]> MetadataAsync(string name)
        {
            using var content = new MemoryStream();
            await TransferAsync(http, new Uri(release, name), content, 1024 * 1024, idle, timer, null).ConfigureAwait(false);
            return content.ToArray();
        }

        var checksums = await MetadataAsync("SHA256SUMS.txt").ConfigureAwait(false);
        var signature = await MetadataAsync("SHA256SUMS.txt.sig").ConfigureAwait(false);
        var valid = key is null ? UpdateKeys.VerifyChecksumSignature(checksums, signature)
            : key.VerifyData(checksums, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        if (!valid)
            throw new CryptographicException("The update checksum signature is invalid.");

        var expected = FindChecksum(checksums, package);
        var targetPath = Path.GetFullPath(destination);
        var stagingPath = Path.Combine(Path.GetDirectoryName(targetPath)!, $".toucan-update-{Guid.NewGuid():N}.tmp");
        var staging = new FileStream(stagingPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using (staging)
            {
                await TransferAsync(http, new Uri(release, package), staging, 512L * 1024 * 1024, idle, timer, progress).ConfigureAwait(false);
                staging.Position = 0;
                var actual = await SHA256.HashDataAsync(staging, ct).ConfigureAwait(false);
                if (!CryptographicOperations.FixedTimeEquals(expected, actual))
                    throw new InvalidDataException("The downloaded update does not match its signed checksum.");
            }

            ct.ThrowIfCancellationRequested();
            File.Move(stagingPath, targetPath);
            return expected;
        }
        finally
        {
            File.Delete(stagingPath);
        }
    }

    internal static bool Allowed(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps &&
        uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        uri.IdnHost is "github.com" or "objects.githubusercontent.com" or "release-assets.githubusercontent.com";

    private static async Task TransferAsync(HttpClient http, Uri uri, Stream output, long limit, TimeSpan idle,
        CancellationTokenSource timer, IProgress<(long Bytes, long? Total)>? progress)
    {
        var ct = timer.Token;
        for (var redirects = 0; ; redirects++)
        {
            if (redirects > 5 || !Allowed(uri))
                throw new NotSupportedException("Refused update host or redirect.");
            timer.CancelAfter(idle);
            using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                if (response.Headers.Location is not { } location || !Uri.TryCreate(uri, location, out var next))
                    throw new NotSupportedException("Invalid update redirect.");
                uri = next;
                continue;
            }
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            if (total > limit) throw new InvalidDataException("Update file exceeds the size limit.");
            using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            var buffer = new byte[81920];
            long reported = 0;
            while (true)
            {
                timer.CancelAfter(idle);
                var count = await input.ReadAsync(buffer, ct).ConfigureAwait(false);
                timer.CancelAfter(Timeout.InfiniteTimeSpan);
                if (count == 0) break;
                if (output.Length + count > limit) throw new InvalidDataException("Update file exceeds the size limit.");
                await output.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
                if (output.Length - reported >= 1024 * 1024)
                {
                    reported = output.Length;
                    progress?.Report((reported, total));
                }
            }
            if (reported != output.Length) progress?.Report((output.Length, total));
            return;
        }
    }

    private static byte[] FindChecksum(byte[] checksums, string package)
    {
        var matches = Encoding.ASCII.GetString(checksums).Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.Length > 66 && line[64..66] == "  " && line[66..] == package)
            .ToArray();
        if (matches.Length != 1 || !matches[0][..64].All(Uri.IsHexDigit))
            throw new InvalidDataException("The update package has no unique signed SHA-256 checksum.");
        return Convert.FromHexString(matches[0].AsSpan(0, 64));
    }

    private static bool VersionForDownload(string version) =>
        version.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-');

    private static bool IsSupportedPackage(string package, string version) =>
        package == $"ToucanSetup-{version}.exe" ||
        package == $"Toucan-{version}-portable-x64.zip" ||
        package == $"Toucan-{version}-osx-arm64.dmg" ||
        package == $"Toucan-{version}-osx-x64.dmg" ||
        package == $"Toucan-{version}-linux-x64.tar.gz" ||
        package == $"Toucan-{version}-linux-arm64.tar.gz";
}
