using System.Net;
using System.Security.Cryptography;
using System.Text;
using Toucan.Core.Updates;
using Xunit;

namespace Toucan.Core.Tests;

public sealed class UpdateDownloadTests
{
    private const string Package = "Toucan-1.0.1-linux-x64.tar.gz";

    private sealed class Handler(Func<Uri, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request.RequestUri!, cancellationToken);
    }

    [Theory]
    [InlineData("https://github.com/x", true)]
    [InlineData("https://objects.githubusercontent.com/x", true)]
    [InlineData("https://release-assets.githubusercontent.com/x", true)]
    [InlineData("http://github.com/x", false)]
    [InlineData("https://github.com.example.org/x", false)]
    [InlineData("https://github.com:8080/x", false)]
    [InlineData("https://user@github.com/x", false)]
    public void OnlyReleaseHostsAreAllowed(string address, bool allowed) =>
        Assert.Equal(allowed, UpdateDownload.Allowed(new Uri(address)));

    [Theory]
    [InlineData("ok")]
    [InlineData("wrong-key")]
    [InlineData("changed-list")]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("checksum")]
    [InlineData("same")]
    [InlineData("redirect")]
    [InlineData("loop")]
    [InlineData("large")]
    [InlineData("silent")]
    [InlineData("cancel")]
    public async Task StagesOnlyVerifiedPackages(string scenario)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var bytes = "package"u8.ToArray();
        var line = Convert.ToHexString(SHA256.HashData(bytes)) + "  " + Package + "\n";
        var list = Encoding.ASCII.GetBytes(scenario switch { "missing" => "", "duplicate" => line + line, _ => line });
        var signature = key.SignData(list, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        if (scenario == "changed-list") list[0] ^= 1;
        using var cancel = new CancellationTokenSource();
        var calls = 0;
        using var http = new HttpClient(new Handler(async (uri, token) =>
        {
            calls++;
            Assert.True(UpdateDownload.Allowed(uri));
            if (uri.AbsolutePath.EndsWith(".txt", StringComparison.Ordinal))
                return new HttpResponseMessage { Content = new ByteArrayContent(list) };
            if (uri.AbsolutePath.EndsWith(".sig", StringComparison.Ordinal))
                return new HttpResponseMessage { Content = new ByteArrayContent(signature) };
            if (scenario == "cancel") cancel.Cancel();
            if (scenario is "silent" or "cancel") await Task.Delay(Timeout.Infinite, token);
            if (scenario is "redirect" or "loop" || (scenario == "ok" && calls == 3))
                return new HttpResponseMessage(HttpStatusCode.Found)
                {
                    Headers = { Location = new Uri(scenario == "redirect" ? "https://example.org/a" : "https://objects.githubusercontent.com/a") }
                };
            var content = new ByteArrayContent(scenario == "checksum" ? [0] : bytes);
            if (scenario == "large") content.Headers.ContentLength = 513L * 1024 * 1024;
            return new HttpResponseMessage { Content = content };
        }));
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, Package);
            var current = new ReleaseVersion(new Version(1, 0, 0), null);
            var target = scenario == "same" ? current : new ReleaseVersion(new Version(1, 0, 1), null);
            async Task<byte[]> Run() => await UpdateDownload.DownloadAsync(http, current, target, Package, path,
                scenario == "wrong-key" ? other : key, TimeSpan.FromMilliseconds(200), null, cancel.Token);
            switch (scenario)
            {
                case "ok":
                    Assert.Equal(SHA256.HashData(bytes), await Run());
                    Assert.Equal(bytes, File.ReadAllBytes(path));
                    Assert.Equal(4, calls);
                    return;
                case "wrong-key" or "changed-list": await Assert.ThrowsAsync<CryptographicException>(Run); break;
                case "same": await Assert.ThrowsAsync<InvalidOperationException>(Run); Assert.Equal(0, calls); break;
                case "redirect" or "loop": await Assert.ThrowsAsync<NotSupportedException>(Run); break;
                case "silent": await Assert.ThrowsAsync<TimeoutException>(Run); break;
                case "cancel": await Assert.ThrowsAnyAsync<OperationCanceledException>(Run); break;
                default: await Assert.ThrowsAsync<InvalidDataException>(Run); break;
            }
            if (scenario is "wrong-key" or "changed-list" or "missing" or "duplicate") Assert.Equal(2, calls);
            Assert.Empty(dir.GetFileSystemInfos());
        }
        finally { dir.Delete(true); }
    }
}
