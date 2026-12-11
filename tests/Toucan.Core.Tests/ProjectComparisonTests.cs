using Microsoft.Extensions.Logging.Abstractions;
using Toucan.Core.Models;
using Toucan.Core.Services;
using Toucan.Core.Tests.Formats;
using Toucan.Plugins;
using Xunit;

namespace Toucan.Core.Tests;

/// <summary>Comparing the open project with another folder of the same keys, and taking the compared text.</summary>
public sealed class ProjectComparisonTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "toucan-compare-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TempFolder.TryDelete(_root);

    private static ProjectService Projects() => new(new FileService(NullLogger<FileService>.Instance), FormatTestHost.SaveStrategies,
        FormatTestHost.Factory, new ProjectModeResolver(), NullLogger<ProjectService>.Instance);

    private string Folder(string name, params (string Path, string Json)[] files)
    {
        var folder = Path.Combine(_root, name);
        foreach (var (path, json) in files)
        {
            var file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, json);
        }
        return folder;
    }

    private static TranslationItem Item(string key, string language, string value) => new() { Namespace = key, Language = language, Value = value };

    private ComparedProject Compared() => ProjectComparison.Load(Projects(), Folder("release",
        ("en/common.json", "{\"title\":\"Home page\",\"save\":\"Save\",\"cancel\":\"Cancel\"}"),
        ("id/common.json", "{\"title\":\"Beranda\",\"save\":\"\"}"),
        ("fr/common.json", "{\"title\":\"Accueil\"}")), Path.Combine(_root, "main"));

    [Fact]
    public void ALoadedComparedProjectIsReadOnly()
    {
        var compared = Compared();

        Assert.Equal("release", compared.Name);
        Assert.Equal(["en", "fr", "id"], compared.Languages.Order(StringComparer.Ordinal));
        var title = compared.Find("common.title", "en")!;
        title.Value = "changed";
        Assert.Equal("Home page", title.Value);
        Assert.False(title.Permissions.EditKeys);
    }

    [Fact]
    public void TheOpenProjectsOwnFolderIsRefused()
    {
        var folder = Folder("main", ("en.json", "{\"a\":\"A\"}"));

        Assert.Throws<InvalidOperationException>(() => ProjectComparison.Load(Projects(), folder, folder));
    }

    [Fact]
    public void LanguagesMatchBySavedChoiceThenCodeThenBaseLanguage()
    {
        var map = ProjectComparison.LanguageMap(["en", "id", "de", "pt-BR", "pt-PT"], ["en-US", "ID", "pt", "de-review", "de"],
            new Dictionary<string, string> { ["de"] = "de-review" });

        Assert.Equal("en-US", map["en"]);
        Assert.Equal("ID", map["id"]);
        Assert.Equal("de-review", map["de"]);
        // Two languages share "pt": neither is guessed.
        Assert.False(map.ContainsKey("pt-BR"));
        Assert.False(map.ContainsKey("pt-PT"));
    }

    [Fact]
    public void EachTranslationGetsAStatus()
    {
        var main = new[]
        {
            Item("common.title", "en", "Home"), Item("common.title", "id", "Beranda"),
            Item("common.save", "en", "Save"), Item("common.save", "id", "Simpan"),
            Item("common.only", "en", "Only here"), Item("common.only", "id", ""),
        };
        var compared = Compared();

        var rows = ProjectComparison.Compare(main, compared, ProjectComparison.LanguageMap(["en", "id"], compared.Languages));
        CompareStatus Of(string key, string language) => rows.Single(r => r.Key == key && r.Language == language).Status;

        Assert.Equal(CompareStatus.Different, Of("common.title", "en"));
        Assert.Equal(CompareStatus.Same, Of("common.title", "id"));
        Assert.Equal(CompareStatus.Same, Of("common.save", "en"));
        Assert.Equal(CompareStatus.EmptyInCompared, Of("common.save", "id"));
        Assert.Equal(CompareStatus.MissingInCompared, Of("common.only", "en"));
        Assert.Equal(CompareStatus.MissingInMain, Of("common.cancel", "en"));
        // A language only the compared project has.
        Assert.Equal(CompareStatus.MissingInMain, Of("common.title", "fr"));
        Assert.Equal(CompareStatus.MissingInMain, ProjectComparison.KeyStatus(rows.Where(r => r.Key == "common.title")));
    }

    [Fact]
    public void TakingComparedTextAddsMissingKeysAndGuardsChangedText()
    {
        var main = new[] { Item("common.title", "en", "Home"), Item("common.title", "id", ""), Item("common.save", "en", "Save"), Item("common.save", "id", "") };
        var compared = Compared();
        var rows = ProjectComparison.Compare(main, compared, ProjectComparison.LanguageMap(["en", "id"], compared.Languages));

        var edit = ProjectComparison.TakeCompared(rows)!;

        var add = Assert.Single(edit.Operations.OfType<AddKey>());
        Assert.Equal("common.cancel", add.Key);
        Assert.Equal("Cancel", add.Values!["en"]);
        var values = edit.Operations.OfType<SetValue>().ToList();
        Assert.Contains(values, v => v is { Key: "common.title", Language: "en", Value: "Home page", ExpectedValue: "Home" });
        Assert.Contains(values, v => v is { Key: "common.title", Language: "id", Value: "Beranda", ExpectedValue: "" });
        Assert.Contains(values, v => v is { Key: "common.title", Language: "fr", Value: "Accueil", ExpectedValue: "" });
        // Same text, or text only this project has, is never touched.
        Assert.DoesNotContain(values, v => v.Key == "common.save");
    }

    [Fact]
    public void NothingToTakeGivesNoEdit()
    {
        var compared = Compared();
        var rows = ProjectComparison.Compare([Item("common.title", "en", "Home page")], compared, new Dictionary<string, string> { ["en"] = "en" })
            .Where(r => r.Key == "common.title" && r.Language == "en");

        Assert.Null(ProjectComparison.TakeCompared(rows));
    }

    [Fact]
    public void TheComparedFolderIsStoredRelativeToTheProject()
    {
        var project = Path.Combine(_root, "work", "app");
        var beside = Path.Combine(_root, "work", "app-release");

        var stored = CompareSettings.StoredFolder(project, beside);

        Assert.Equal("../app-release", stored);
        Assert.Equal(Path.GetFullPath(beside), new CompareSettings { Folder = stored }.FullFolder(project));
    }

    [Fact]
    public void TheCompareLinkIsKeptInTheManifest()
    {
        var folder = Folder("main", ("en.json", "{\"a\":\"A\"}"));
        var settings = ProjectSettings.CreateDefault(folder);
        settings.Compare = new CompareSettings { Folder = "../release", Languages = { ["en"] = "en-US" } };
        settings.Save();

        var loaded = ProjectSettings.LoadFrom(folder)!;

        Assert.Equal("../release", loaded.Compare!.Folder);
        Assert.Equal("en-US", loaded.Compare.Languages["en"]);
    }
}
