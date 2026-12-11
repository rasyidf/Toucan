using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Toucan.Avalonia.ViewModels;
using Toucan.Core.Models;
using Toucan.Plugins;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// Saving keeps each JSON file in its own shape. Files are flat (<c>"home.title"</c>) or nested (<c>"home": { "title" }</c>),
/// laid out in the folder structures projects use, and the key layout setting (Inherit, Literal, Dotted, Nested; on
/// the project or on one file) decides how new keys are written. Untouched files stay as they were, and no stray files
/// appear.
/// </summary>
public sealed class SaveLayoutTests
{
    /// <summary>Folder structures: where the file for a language and namespace lives.</summary>
    public static readonly Dictionary<string, Func<string, string, string>> Structures = new()
    {
        ["lang.json"] = (lang, _) => $"{lang}.json",
        ["lang/ns.json"] = (lang, ns) => $"{lang}/{ns}.json",
        ["ns/lang.json"] = (lang, ns) => $"{ns}/{lang}.json",
        ["ns-lang.json"] = (lang, ns) => $"{ns}-{lang}.json",
        ["ns.lang.json"] = (lang, ns) => $"{ns}.{lang}.json",
        ["locales/lang/ns.json"] = (lang, ns) => $"locales/{lang}/{ns}.json",
        ["i18n/lang/ns.json"] = (lang, ns) => $"i18n/{lang}/{ns}.json",
    };

    private static readonly string[] Languages = ["en", "id"];

    private static bool Namespaced(string structure) => structure != "lang.json";

    private static IEnumerable<string> Namespaces(string structure) => Namespaced(structure) ? ["common", "auth"] : [""];

    private static string Prefix(string ns) => ns.Length == 0 ? "" : ns + ".";

    private static string Content(string lang, string ns, bool flat)
    {
        var (title, save) = lang == "en" ? ("Home", "Save") : ("Beranda", "Simpan");
        if (ns == "auth") (title, save) = lang == "en" ? ("Sign in", "Continue") : ("Masuk", "Lanjut");
        return flat
            ? $"{{\n  \"home.title\": \"{title}\",\n  \"home.save\": \"{save}\"\n}}\n"
            : $"{{\n  \"home\": {{\n    \"title\": \"{title}\",\n    \"save\": \"{save}\"\n  }}\n}}\n";
    }

    /// <summary>Writes every language and namespace of <paramref name="structure"/>; returns the project folder.</summary>
    private static string Project(TestHost host, string structure, bool flat, string name = "project")
    {
        var root = Path.Combine(host.Root, name);
        foreach (var lang in Languages)
            foreach (var ns in Namespaces(structure))
                Write(root, Structures[structure](lang, ns), Content(lang, ns, flat));
        return root;
    }

    private static void Write(string root, string relative, string content)
    {
        var file = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    private static JsonObject Json(string root, string relative) => (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(root, relative)))!;

    private static Dictionary<string, string> Snapshot(string root) =>
        Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}.toucan", StringComparison.Ordinal))
            .ToDictionary(f => Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText);

    /// <summary>The shape a key was written in: flat (one property named "home.subtitle") or nested.</summary>
    private static string ShapeOf(JsonObject file, string key)
    {
        if (file.ContainsKey(key)) return "flat";
        JsonNode? node = file;
        foreach (var part in key.Split('.'))
        {
            if (node is not JsonObject obj || !obj.TryGetPropertyValue(part, out node)) return "missing";
        }
        return "nested";
    }

    private static async Task<MainWindowViewModel> Open(TestHost host, string root)
    {
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);
        Assert.True(vm.HasProject, string.Join(" | ", host.Messages.Shown));
        return vm;
    }

    /// <summary>Opens the folder once to write its toucan.tproj with <paramref name="layout"/> on the project or on every file.</summary>
    private static async Task Configure(TestHost host, string root, ResourceLayout layout, bool perFile)
    {
        var vm = await Open(host, root);
        var settings = vm.ProjectSettings!;
        if (perFile)
            foreach (var document in settings.ResourceDocuments)
                document.Resource = document.Resource with { Options = document.Resource.Options with { Layout = layout } };
        else settings.ResourceOptions = settings.ResourceOptions with { Layout = layout };
        settings.Save();
    }

    private static async Task AddKeyAndSave(TestHost host, MainWindowViewModel vm, string key)
    {
        await vm.CreateNewItemAsync(key);
        Assert.True(vm.ApplyWorkspaceEdit("test", new WorkspaceEdit().SetValue(key, "en", "Subtitle")).Applied);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Empty(host.Messages.Shown);
    }

    public static TheoryData<string, bool> EveryStructure()
    {
        var data = new TheoryData<string, bool>();
        foreach (var structure in Structures.Keys) { data.Add(structure, true); data.Add(structure, false); }
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(EveryStructure))]
    public async Task EveryStructureOpensWithItsLanguagesAndNamespaces(string structure, bool flat)
    {
        using var host = new TestHost();
        var vm = await Open(host, Project(host, structure, flat));

        Assert.Equal(Languages, vm.AllTranslation.Select(t => t.Language).Distinct().Order());
        var expected = Namespaces(structure).SelectMany(ns => new[] { Prefix(ns) + "home.title", Prefix(ns) + "home.save" }).Order();
        Assert.Equal(expected, vm.AllTranslation.Select(t => t.Namespace).Distinct().Order());
    }

    [AvaloniaTheory]
    [MemberData(nameof(EveryStructure))]
    public async Task EditingAValueChangesOnlyThatValue(string structure, bool flat)
    {
        using var host = new TestHost();
        var root = Project(host, structure, flat);
        var before = Snapshot(root);
        var vm = await Open(host, root);
        var ns = Namespaces(structure).Last();
        var file = Structures[structure]("id", ns);

        Assert.True(vm.ApplyWorkspaceEdit("test", new WorkspaceEdit().SetValue(Prefix(ns) + "home.title", "id", "Halaman")).Applied);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(host.Messages.Shown);
        var after = Snapshot(root);
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        Assert.Equal(before[file].Replace(ns == "auth" ? "Masuk" : "Beranda", "Halaman", StringComparison.Ordinal), after[file]);
        foreach (var other in before.Keys.Where(k => k != file)) Assert.Equal(before[other], after[other]);
    }

    [AvaloniaTheory]
    [MemberData(nameof(EveryStructure))]
    public async Task ANewKeyFollowsTheShapeOfItsFile(string structure, bool flat)
    {
        using var host = new TestHost();
        var root = Project(host, structure, flat);
        var before = Snapshot(root);
        var vm = await Open(host, root);
        var ns = Namespaces(structure).First();

        await AddKeyAndSave(host, vm, Prefix(ns) + "home.subtitle");

        Assert.Equal(before.Keys.Order(), Snapshot(root).Keys.Order());
        foreach (var lang in Languages)
        {
            var file = Json(root, Structures[structure](lang, ns));
            Assert.Equal(flat ? "flat" : "nested", ShapeOf(file, "home.subtitle"));
            Assert.Equal(flat ? "flat" : "nested", ShapeOf(file, "home.title"));
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(EveryStructure))]
    public async Task ANewLanguageCopiesTheShapeAndStructure(string structure, bool flat)
    {
        using var host = new TestHost();
        var root = Project(host, structure, flat);
        var vm = await Open(host, root);

        await vm.AddLanguageAsync("fr");
        Assert.True(vm.ApplyWorkspaceEdit("test", new WorkspaceEdit().SetValue(Prefix(Namespaces(structure).First()) + "home.title", "fr", "Accueil")).Applied);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(host.Messages.Shown);
        var expected = Languages.Append("fr").SelectMany(lang => Namespaces(structure).Select(ns => Structures[structure](lang, ns))).Order();
        Assert.Equal(expected, Snapshot(root).Keys.Order());
        var fr = Json(root, Structures[structure]("fr", Namespaces(structure).First()));
        Assert.Equal(flat ? "flat" : "nested", ShapeOf(fr, "home.title"));
    }

    public static TheoryData<ResourceLayout, bool, bool> EverySetting()
    {
        var data = new TheoryData<ResourceLayout, bool, bool>();
        foreach (var layout in new[] { ResourceLayout.Literal, ResourceLayout.Dotted, ResourceLayout.Nested })
            foreach (var perFile in new[] { false, true })
                foreach (var flat in new[] { true, false })
                    data.Add(layout, perFile, flat);
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(EverySetting))]
    public async Task TheKeyLayoutSettingDecidesHowNewKeysAreWritten(ResourceLayout layout, bool perFile, bool flat)
    {
        using var host = new TestHost();
        var root = Project(host, "lang/ns.json", flat);
        await Configure(host, root, layout, perFile);
        var vm = await Open(host, root);

        await AddKeyAndSave(host, vm, "common.home.subtitle");

        var file = Json(root, "en/common.json");
        Assert.Equal(layout == ResourceLayout.Nested ? "nested" : "flat", ShapeOf(file, "home.subtitle"));
        // Keys already in the file keep their shape.
        Assert.Equal(flat ? "flat" : "nested", ShapeOf(file, "home.title"));
    }

    [AvaloniaTheory]
    [MemberData(nameof(EverySetting))]
    public async Task TheKeyLayoutSettingHoldsForOneFilePerLanguage(ResourceLayout layout, bool perFile, bool flat)
    {
        using var host = new TestHost();
        var root = Project(host, "lang.json", flat);
        await Configure(host, root, layout, perFile);
        var vm = await Open(host, root);

        await AddKeyAndSave(host, vm, "home.subtitle");

        var file = Json(root, "en.json");
        Assert.Equal(layout == ResourceLayout.Nested ? "nested" : "flat", ShapeOf(file, "home.subtitle"));
        Assert.Equal(flat ? "flat" : "nested", ShapeOf(file, "home.title"));
    }

    [AvaloniaFact]
    public async Task VersionFoldersStayApart()
    {
        using var host = new TestHost();
        var root = Path.Combine(host.Root, "versions");
        foreach (var version in new[] { "v1", "v2" })
            foreach (var lang in Languages)
                Write(root, $"{version}/{lang}/common.json", Content(lang, "common", flat: false));
        var before = Snapshot(root);
        var vm = await Open(host, root);

        // Both versions are loaded, each under its own key.
        Assert.Equal(8, vm.AllTranslation.Count(t => t.Value.Length > 0));
        Assert.Equal(4, vm.AllTranslation.Select(t => t.Namespace).Distinct().Count());
        var v2 = vm.AllTranslation.Single(t => t.Language == "id" && t.Namespace.EndsWith("home.title", StringComparison.Ordinal) && t.Namespace.Contains("v2", StringComparison.Ordinal));
        Assert.True(vm.ApplyWorkspaceEdit("test", new WorkspaceEdit().SetValue(v2.Namespace, "id", "Halaman")).Applied);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(host.Messages.Shown);
        var after = Snapshot(root);
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        Assert.Equal(before["v1/id/common.json"], after["v1/id/common.json"]);
        Assert.Contains("Halaman", after["v2/id/common.json"], StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task AFlatAndANestedFileInOneProjectEachKeepTheirShape()
    {
        using var host = new TestHost();
        var root = Path.Combine(host.Root, "mixed");
        foreach (var lang in Languages)
        {
            Write(root, $"{lang}/common.json", Content(lang, "common", flat: true));
            Write(root, $"{lang}/auth.json", Content(lang, "auth", flat: false));
        }
        var vm = await Open(host, root);

        await AddKeyAndSave(host, vm, "common.home.subtitle");
        await AddKeyAndSave(host, vm, "auth.home.subtitle");

        Assert.Equal("flat", ShapeOf(Json(root, "en/common.json"), "home.subtitle"));
        Assert.Equal("nested", ShapeOf(Json(root, "en/auth.json"), "home.subtitle"));
    }
}
