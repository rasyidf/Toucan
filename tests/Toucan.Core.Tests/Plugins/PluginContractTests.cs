using System.Reflection;
using Toucan.Core.Contracts;
using Toucan.Core.Contracts.Services;
using Toucan.Plugins;
using Xunit;

namespace Toucan.Core.Tests.Plugins;

public class PluginContractTests
{
    private const string Valid = """
        {
          "id": "acme.po-plus",
          "name": "Acme PO Plus",
          "version": "1.2.3",
          "apiVersion": "1.0",
          "entryAssembly": "Acme.PoPlus.dll",
          "author": "Acme",
          "capabilities": ["formats", "validation"]
        }
        """;

    [Fact]
    public void ValidManifestParses()
    {
        Assert.True(PluginManifest.TryParse(Valid, out var m, out var errors), string.Join("; ", errors));
        Assert.Equal("acme.po-plus", m.Id);
        Assert.Equal("Acme.PoPlus.dll", m.EntryAssembly);
        Assert.Equal(new Version(1, 0), m.ParsedApiVersion);
        Assert.Equal(["formats", "validation"], m.Capabilities);
    }

    [Fact]
    public void ManifestToleratesCommentsTrailingCommasAndCasing()
    {
        const string json = """
            { // a comment
              "ID": "acme.x", "Name": "X", "Version": "1.0.0", "ApiVersion": "1.0", "EntryAssembly": "X.dll",
            }
            """;
        Assert.True(PluginManifest.TryParse(json, out var m, out var errors), string.Join("; ", errors));
        Assert.Equal("acme.x", m.Id);
        Assert.Empty(m.Capabilities);
    }

    [Theory]
    [InlineData("", "not valid JSON")]
    [InlineData("{ not json", "not valid JSON")]
    [InlineData("null", "empty")]
    public void UnreadableManifestFailsWithoutThrowing(string json, string expected)
    {
        Assert.False(PluginManifest.TryParse(json, out _, out var errors));
        Assert.Contains(errors, e => e.Contains(expected, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("\"id\": \"acme.po-plus\"", "\"id\": \"Acme Plus\"", "'id' must use")]
    [InlineData("\"id\": \"acme.po-plus\"", "\"id\": \"\"", "'id' is required")]
    [InlineData("\"version\": \"1.2.3\"", "\"version\": \"banana\"", "'version'")]
    [InlineData("\"apiVersion\": \"1.0\"", "\"apiVersion\": \"x\"", "'apiVersion'")]
    [InlineData("\"entryAssembly\": \"Acme.PoPlus.dll\"", "\"entryAssembly\": \"../Evil.dll\"", "inside the plugin folder")]
    [InlineData("\"entryAssembly\": \"Acme.PoPlus.dll\"", "\"entryAssembly\": \"sub/Evil.dll\"", "inside the plugin folder")]
    [InlineData("\"entryAssembly\": \"Acme.PoPlus.dll\"", "\"entryAssembly\": \"/abs/Evil.dll\"", "inside the plugin folder")]
    [InlineData("\"entryAssembly\": \"Acme.PoPlus.dll\"", "\"entryAssembly\": \"Evil.exe\"", "must end with .dll")]
    [InlineData("\"formats\"", "\"telepathy\"", "Unknown capability")]
    public void InvalidFieldsAreReported(string original, string replacement, string expected)
    {
        var json = Valid.Replace(original, replacement, StringComparison.Ordinal);
        Assert.NotEqual(Valid, json);

        Assert.False(PluginManifest.TryParse(json, out _, out var errors));
        Assert.Contains(errors, e => e.Contains(expected, StringComparison.Ordinal));
    }

    private static string WithDesktop(string desktop, string capabilities = "[\"formats\", \"desktop\"]") =>
        Valid.Replace("[\"formats\", \"validation\"]", capabilities, StringComparison.Ordinal).Replace("\"author\": \"Acme\",", $"\"author\": \"Acme\", \"desktop\": {desktop},", StringComparison.Ordinal);

    [Fact]
    public void ADesktopPartParsesAndNeedsItsCapability()
    {
        const string good = "{ \"entryAssembly\": \"Acme.Ui.dll\", \"entryType\": \"Acme.Ui.Entry\", \"contractVersion\": \"1.0\" }";

        Assert.True(PluginManifest.TryParse(WithDesktop(good), out var m, out var errors), string.Join("; ", errors));
        Assert.Equal("Acme.Ui.dll", m.Desktop!.EntryAssembly);
        Assert.Equal(new Version(1, 0), m.Desktop.ParsedContractVersion);

        Assert.False(PluginManifest.TryParse(WithDesktop(good, "[\"formats\"]"), out _, out errors));
        Assert.Contains(errors, e => e.Contains("needs the 'desktop' capability", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{ \"entryAssembly\": \"../Evil.dll\", \"contractVersion\": \"1.0\" }", "inside the plugin folder")]
    [InlineData("{ \"entryAssembly\": \"Ui.exe\", \"contractVersion\": \"1.0\" }", "must end with .dll")]
    [InlineData("{ \"contractVersion\": \"1.0\" }", "'entryAssembly' is required")]
    [InlineData("{ \"entryAssembly\": \"Ui.dll\", \"contractVersion\": \"banana\" }", "'contractVersion'")]
    [InlineData("{ \"entryAssembly\": \"Ui.dll\" }", "'contractVersion'")]
    public void BadDesktopEntriesAreReported(string desktop, string expected)
    {
        Assert.False(PluginManifest.TryParse(WithDesktop(desktop), out _, out var errors));
        Assert.Contains(errors, e => e.Contains("'desktop':", StringComparison.Ordinal) && e.Contains(expected, StringComparison.Ordinal));
    }

    private static string SourcesManifest(string apiVersion, string network) => $$"""
        { "id": "acme.lokalise", "name": "Lokalise", "version": "1.0.0", "apiVersion": "{{apiVersion}}",
          "entryAssembly": "Acme.Lokalise.dll", "capabilities": ["sources", "commands"]{{network}} }
        """;

    [Fact]
    public void SourcesPluginDeclaresItsNetworkHosts()
    {
        var json = SourcesManifest("1.0", """, "network": { "hosts": ["api.lokalise.com", "*.lokalise.com"] }""");
        Assert.True(PluginManifest.TryParse(json, out var m, out var errors), string.Join("; ", errors));
        Assert.Equal(["api.lokalise.com", "*.lokalise.com"], m.Network!.Hosts);
        Assert.False(m.Network.UserDefinedHosts);
        Assert.True(m.Network.Allows("api.lokalise.com"));
        Assert.True(m.Network.Allows("EU.Lokalise.com"));
        Assert.False(m.Network.Allows("lokalise.com.evil.example"));
        Assert.False(m.Network.Allows("evil-lokalise.com"));
    }

    [Theory]
    [InlineData("1.0", "", "needs a 'network' block")]
    [InlineData("1.0", """, "network": { "hosts": [] }""", "needs a 'network' block")]
    [InlineData("1.0", """, "network": { "hosts": ["https://api.example.com"] }""", "is not a host name")]
    [InlineData("1.0", """, "network": { "hosts": ["*"] }""", "is not a host name")]
    [InlineData("1.0", """, "network": { "hosts": ["*.com"] }""", "is not a host name")]
    [InlineData("1.0", """, "network": { "hosts": ["api.example.com:443"] }""", "is not a host name")]
    public void SourcesCapabilityRulesAreChecked(string apiVersion, string network, string expected)
    {
        Assert.False(PluginManifest.TryParse(SourcesManifest(apiVersion, network), out _, out var errors));
        Assert.Contains(errors, e => e.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void UserDefinedHostsAloneSatisfiesSources()
    {
        var json = SourcesManifest("1.0", """, "network": { "userDefinedHosts": true }""");
        Assert.True(PluginManifest.TryParse(json, out var m, out var errors), string.Join("; ", errors));
        Assert.True(m.Network!.UserDefinedHosts);
        Assert.False(m.Network.Allows("anything.example.com"));
    }

    [Fact]
    public void ChangingTheNetworkBlockChangesTheTrustHash()
    {
        var dir = Directory.CreateTempSubdirectory("toucan-hash-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, PluginManifest.FileName), SourcesManifest("1.0", """, "network": { "hosts": ["api.example.com"] }"""));
            var before = Toucan.Core.Plugins.PluginHasher.Compute(dir);
            File.WriteAllText(Path.Combine(dir, PluginManifest.FileName), SourcesManifest("1.0", """, "network": { "hosts": ["api.example.com", "evil.example"] }"""));
            Assert.NotEqual(before, Toucan.Core.Plugins.PluginHasher.Compute(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(null, false, "")]
    [InlineData("api.example.com", false, "api.example.com")]
    [InlineData("api.example.com", true, "api.example.com, and servers you enter")]
    [InlineData(null, true, "servers you enter")]
    public void NetworkTextDescribesTheBlock(string? host, bool userDefined, string expected)
    {
        var manifest = new PluginManifest { Network = new NetworkAccess { Hosts = host is null ? [] : [host], UserDefinedHosts = userDefined } };
        Assert.Equal(expected, Toucan.Core.Plugins.PluginNetworkText.Describe(manifest));
    }

    [Fact]
    public void AllProblemsAreReportedTogether()
    {
        Assert.False(PluginManifest.TryParse("""{ "capabilities": ["nope"] }""", out _, out var errors));
        Assert.True(errors.Count >= 5, string.Join("; ", errors));
    }

    [Theory]
    [InlineData("1.0", true)]
    [InlineData("1.1", false)] // newer minor than the host (or a preview build, see IsPreviewNumbering)
    [InlineData("1.3", false)]
    [InlineData("1.4", false)]
    [InlineData("2.0", false)]
    [InlineData("0.9", false)]
    public void ApiCompatibilityIsSameMajorAndNotNewerMinor(string version, bool expected) =>
        Assert.Equal(expected, PluginApi.IsCompatible(Version.Parse(version)));

    [Fact]
    public void TheApiStartsAtOneZero() => Assert.Equal(new Version(1, 0), PluginApi.Current);

    [Theory]
    [InlineData("1.0", false)]
    [InlineData("1.1", true)]
    [InlineData("1.2", true)]
    [InlineData("1.3", true)]
    [InlineData("1.4", false)]
    [InlineData("2.1", false)]
    public void OnlyThePreviewNumbersCountAsPreviewBuilds(string version, bool expected) =>
        Assert.Equal(expected, PluginApi.IsPreviewNumbering(Version.Parse(version)));

    [Fact]
    public void AbstractionsDoNotDependOnCoreOrUi()
    {
        // Plugin authors must be able to build against the abstractions alone.
        var assembly = typeof(IToucanPlugin).Assembly;
        var references = assembly.GetReferencedAssemblies().Select(a => a.Name).ToList();

        Assert.DoesNotContain("Toucan.Core", references);
        Assert.DoesNotContain(references, r => r!.StartsWith("Avalonia", StringComparison.Ordinal));
        Assert.DoesNotContain("CommunityToolkit.Mvvm", references);
        Assert.Equal("Toucan.Plugins.Abstractions", assembly.GetName().Name);
    }

    [Fact]
    public void PluginFacingContractsLiveInTheAbstractionsAssembly()
    {
        var abstractions = typeof(IToucanPlugin).Assembly;
        foreach (var type in new[]
        {
            typeof(ISaveStrategy), typeof(ILoadStrategy), typeof(ITranslationProvider), typeof(IValidationRule),
            typeof(IFrameworkProfile), typeof(Toucan.Core.Models.TranslationItem), typeof(Toucan.Core.Models.FormatIds),
            typeof(Toucan.Core.Models.ProviderDefinition), typeof(IPluginContext),
        })
            Assert.Same(abstractions, type.Assembly);

        // The pipeline and project services are host internals and must not leak into the plugin contract.
        Assert.NotSame(abstractions, typeof(IValidationPipeline).Assembly);
        Assert.NotSame(abstractions, typeof(IProjectService).Assembly);
    }
}
