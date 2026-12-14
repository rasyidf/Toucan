using System.Security.Cryptography;
using System.Text;

namespace Toucan.Core.Updates;

/// <summary>Downloads an official release package and stages it only after authentication and checksum verification.</summary>
public static class UpdateDownload
{
    public static async Task<byte[]> DownloadAsync(HttpClient http, ReleaseVersion current, ReleaseVersion target,
        string package, string destination, CancellationToken ct = default)
    {
        if (target <= current)
            throw new InvalidOperationException("The update must be newer than the running version.");

        var version = target.ToString();
        if (!VersionForDownload(version) || !IsSupportedPackage(package, version))
            throw new ArgumentException("The package is not an update asset for the requested version.", nameof(package));

        var release = new Uri($"https://github.com/rasyidf/Toucan/releases/download/v{version}/");
        var checksums = await http.GetByteArrayAsync(new Uri(release, "SHA256SUMS.txt"), ct).ConfigureAwait(false);
        var signature = await http.GetByteArrayAsync(new Uri(release, "SHA256SUMS.txt.sig"), ct).ConfigureAwait(false);
        if (!UpdateKeys.VerifyChecksumSignature(checksums, signature))
            throw new InvalidDataException("The update checksum signature is invalid.");

        var expected = FindChecksum(checksums, package);
        var targetPath = Path.GetFullPath(destination);
        var stagingPath = Path.Combine(Path.GetDirectoryName(targetPath)!, $".toucan-update-{Guid.NewGuid():N}.tmp");
        using var download = await http.GetStreamAsync(new Uri(release, package), ct).ConfigureAwait(false);
        var staging = new FileStream(stagingPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using (staging)
            {
                var buffer = new byte[81920];
                int count;
                while ((count = await download.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    if (staging.Length + count > 512L * 1024 * 1024)
                        throw new InvalidDataException("Update exceeds 512 MiB.");
                    await staging.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
                }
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
