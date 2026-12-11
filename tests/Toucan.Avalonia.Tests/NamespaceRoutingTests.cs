using Avalonia.Headless.XUnit;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// Projects split into namespace files (<c>en/common.json</c>), including two language packs compared side by side
/// (<c>en</c>, <c>id</c> beside <c>en-review</c>, <c>id-review</c>) that rarely hold the same files: new keys, new
/// languages and saves find a file for every language.
/// </summary>
public sealed class NamespaceRoutingTests
{
    private static string Write(TestHost host, string name, params (string Path, string Json)[] files)
    {
        var root = Path.Combine(host.Root, name);
        foreach (var (path, json) in files)
        {
            var file = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, json);
        }
        return root;
    }

    private static string Read(string root, string path) => File.ReadAllText(Path.Combine(root, path));

    private static string ComparePacks(TestHost host) => Write(host, "compare",
        ("pack-a/en/common.json", "{\"home\":{\"title\":\"Home\",\"save\":\"Save\"}}"),
        ("pack-a/id/common.json", "{\"home\":{\"title\":\"Beranda\"}}"),
        ("pack-b/en-review/common.json", "{\"home\":{\"title\":\"Home page\",\"cancel\":\"Cancel\"}}"),
        ("pack-b/id-review/common.json", "{\"home\":{\"title\":\"Halaman\"}}"),
        ("pack-b/en-review/extra.json", "{\"only\":\"In the review pack\"}"));

    [AvaloniaFact]
    public async Task ComparedLanguagePacksSaveANamespaceOnlyOnePackHas()
    {
        using var host = new TestHost();
        var root = ComparePacks(host);
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);
        Assert.True(vm.HasProject);

        await vm.CreateNewItemAsync("extra.more");
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(host.Messages.Shown);
        // Each language's missing file goes beside that language's other files.
        Assert.Contains("\"more\"", Read(root, "pack-a/en/extra.json"), StringComparison.Ordinal);
        Assert.Contains("\"more\"", Read(root, "pack-a/id/extra.json"), StringComparison.Ordinal);
        Assert.Contains("\"more\"", Read(root, "pack-b/id-review/extra.json"), StringComparison.Ordinal);
        Assert.Contains("In the review pack", Read(root, "pack-b/en-review/extra.json"), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root, "pack-b/en/extra.json")));
    }

    [AvaloniaFact]
    public async Task AKeyWithoutANamespaceAsksForOne()
    {
        using var host = new TestHost();
        var root = ComparePacks(host);
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);
        host.Dialogs.Picks.Enqueue("common");

        await vm.CreateNewItemAsync("hello");
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Contains(vm.AllTranslation, t => t.Namespace == "common.hello");
        Assert.Contains("\"hello\"", Read(root, "pack-a/en/common.json"), StringComparison.Ordinal);
        Assert.Contains("\"hello\"", Read(root, "pack-b/en-review/common.json"), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task CancellingTheNamespaceAddsNoKey()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(ComparePacks(host));
        var before = vm.AllTranslation.Count;

        await vm.CreateNewItemAsync("hello");

        Assert.Equal(before, vm.AllTranslation.Count);
    }

    [AvaloniaFact]
    public async Task AKeyInANewNamespaceAddsItsFileForEveryLanguage()
    {
        using var host = new TestHost();
        var root = ComparePacks(host);
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);

        await vm.CreateNewItemAsync("checkout.pay");
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(host.Messages.Shown);
        foreach (var file in new[] { "pack-a/en/checkout.json", "pack-a/id/checkout.json", "pack-b/en-review/checkout.json", "pack-b/id-review/checkout.json" })
            Assert.Contains("\"pay\"", Read(root, file), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task ANewLanguageGetsOneFilePerNamespace()
    {
        using var host = new TestHost();
        var root = Write(host, "namespaced",
            ("en/common.json", "{\"title\":\"Home\"}"), ("en/auth.json", "{\"login\":\"Log in\"}"), ("id/common.json", "{\"title\":\"Beranda\"}"));
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);

        await vm.AddLanguageAsync("fr");
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.True(await vm.TryCloseProjectAsync());
        await vm.OpenProjectAsync(root);

        Assert.Empty(host.Messages.Shown);
        Assert.False(File.Exists(Path.Combine(root, "fr.json")));
        Assert.Contains("\"title\"", Read(root, "fr/common.json"), StringComparison.Ordinal);
        Assert.Contains("\"login\"", Read(root, "fr/auth.json"), StringComparison.Ordinal);
        Assert.Contains(vm.AllTranslation, t => t.Language == "fr" && t.Namespace == "auth.login");
        Assert.Contains(vm.AllTranslation, t => t.Language == "id" && t.Namespace == "auth.login");
    }

    [AvaloniaFact]
    public async Task LanguageFilesInsideAProjectFolderAreReadAsLanguages()
    {
        using var host = new TestHost();
        var root = Write(host, "packs",
            ("app-one/en.json", "{\"a\":\"A\"}"), ("app-one/id.json", "{\"a\":\"Ai\"}"), ("app-two/en-review.json", "{\"a\":\"A2\"}"));
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);

        Assert.Contains(vm.AllTranslation, t => t.Language == "en" && t.Namespace == "a" && t.Value == "A");
        Assert.Contains(vm.AllTranslation, t => t.Language == "en-review" && t.Namespace == "a" && t.Value == "A2");
        Assert.DoesNotContain(vm.AllTranslation, t => t.Language.StartsWith("app-", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task AKeyWithoutANamespaceAsksForOneInAnI18nextFolder()
    {
        using var host = new TestHost();
        var root = Write(host, "i18next-compare",
            ("locales/en/common.json", "{\"title\":\"Home\"}"), ("locales/en-review/common.json", "{\"title\":\"Home page\"}"),
            ("locales/en-review/extra.json", "{\"only\":\"In the review pack\"}"));
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);
        Assert.True(vm.HasDocumentNavigation);
        host.Dialogs.Picks.Enqueue("common");

        await vm.CreateNewItemAsync("hello");
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(host.Messages.Shown);
        Assert.Contains("\"hello\"", Read(root, "locales/en/common.json"), StringComparison.Ordinal);
        Assert.Contains("\"hello\"", Read(root, "locales/en-review/common.json"), StringComparison.Ordinal);
    }
}
