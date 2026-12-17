using Avalonia.Headless.XUnit;
using Toucan.Avalonia.ViewModels;
using Toucan.Core.Models;
using Toucan.Core.Services;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// Project → Compare with Folder: another folder with the same keys opens read-only beside the project, every card shows
/// the compared text, and the compared text is taken one translation at a time, per card, or reviewed in bulk. The link is
/// kept in the project file and reopens with the project.
/// </summary>
public sealed class CompareTests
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

    private static string MainProject(TestHost host) => Write(host, "main",
        ("en/common.json", "{\"home\":{\"title\":\"Home\",\"save\":\"Save\"}}"),
        ("id/common.json", "{\"home\":{\"title\":\"Beranda\",\"save\":\"\"}}"));

    private static string Other(TestHost host, string name = "other") => Write(host, name,
        ("en/common.json", "{\"home\":{\"title\":\"Home page\",\"save\":\"Save\",\"cancel\":\"Cancel\"}}"),
        ("id/common.json", "{\"home\":{\"title\":\"Beranda\",\"save\":\"Simpan\",\"cancel\":\"Batal\"}}"),
        ("fr/common.json", "{\"home\":{\"title\":\"Accueil\"}}"));

    private static async Task<(TestHost Host, MainWindowViewModel Vm, string Main, string Other)> Compared()
    {
        var host = new TestHost();
        var main = MainProject(host);
        var other = Other(host);
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(main);
        // A saved project: the compare link goes into its existing toucan.tproj.
        vm.ProjectSettings!.Save();
        host.Dialogs.Folders.Enqueue(other);
        await vm.CompareWithFolderCommand.ExecuteAsync(null);
        return (host, vm, main, other);
    }

    private static string Value(MainWindowViewModel vm, string key, string language) =>
        vm.AllTranslation.Single(t => t.Namespace == key && t.Language == language).Value;

    private static ProjectSettings Manifest(string root) => ProjectSettings.LoadFrom(root)!;

    [AvaloniaFact]
    public async Task EveryCardShowsTheComparedText()
    {
        var (host, vm, main, _) = await Compared();
        using var _host = host;

        Assert.Empty(host.Messages.Shown);
        Assert.True(vm.IsComparing);
        Assert.All(vm.PageData, g => Assert.NotNull(g.Compared));
        var title = vm.PageData.Single(g => g.Namespace == "common.home.title").Compared!;
        Assert.False(title.IsSame);
        var en = title.Rows.Single(r => r.Language == "en");
        Assert.Equal("Home page", en.ComparedText);
        Assert.Equal(CompareStatus.Different, en.Row.Status);
        Assert.Equal(CompareStatus.Same, title.Rows.Single(r => r.Language == "id").Row.Status);
        // fr is only in the compared project: shown under its own code.
        Assert.Contains(title.Rows, r => r.Language == "fr" && r.Row.Status == CompareStatus.MissingInMain);
        Assert.Equal(["common.home.cancel"], vm.Compare!.OnlyInCompared.Select(g => g.Key));
        // Comparing changes nothing in the project but the remembered link.
        Assert.False(vm.IsDirty);
        Assert.Equal("../other", Manifest(main).Compare!.Folder.Replace('\\', '/'));
    }

    [AvaloniaFact]
    public async Task TheComparedSideFollowsEditsOnTheCard()
    {
        var (host, vm, _, _) = await Compared();
        using var _host = host;
        var card = vm.PageData.Single(g => g.Namespace == "common.home.title");

        card.AllItems.Single(i => i.Model.Language == "en").Value = "Home page";

        Assert.Equal(CompareStatus.Same, card.Compared!.Rows.Single(r => r.Language == "en").Row.Status);
    }

    [AvaloniaFact]
    public async Task TakingOneTranslationIsAnUndoableEdit()
    {
        var (host, vm, main, other) = await Compared();
        using var _host = host;
        var row = vm.PageData.Single(g => g.Namespace == "common.home.title").Compared!.Rows.Single(r => r.Language == "en");

        await row.TakeCommand.ExecuteAsync(null);

        Assert.Equal("Home page", Value(vm, "common.home.title", "en"));
        Assert.True(vm.IsDirty);
        Assert.Equal(CompareStatus.Same, vm.PageData.Single(g => g.Namespace == "common.home.title").Compared!.Rows.Single(r => r.Language == "en").Row.Status);

        vm.UndoCommand.Execute(null);
        Assert.Equal("Home", Value(vm, "common.home.title", "en"));
        // The compared folder is never written.
        Assert.Contains("Home page", File.ReadAllText(Path.Combine(other, "en/common.json")), StringComparison.Ordinal);
        Assert.Contains("\"Home\"", File.ReadAllText(Path.Combine(main, "en/common.json")), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task TakeAllFillsTheCardAndAddsTheLanguageItLacks()
    {
        var (host, vm, main, _) = await Compared();
        using var _host = host;
        var card = vm.PageData.Single(g => g.Namespace == "common.home.title").Compared!;

        await card.TakeAllCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(host.Messages.Shown);
        Assert.Equal("Home page", Value(vm, "common.home.title", "en"));
        Assert.Equal("Accueil", Value(vm, "common.home.title", "fr"));
        Assert.Contains("Accueil", File.ReadAllText(Path.Combine(main, "fr/common.json")), StringComparison.Ordinal);
        // The added language stays paired, so its comparison keeps showing.
        Assert.Equal(CompareStatus.Same, vm.PageData.Single(g => g.Namespace == "common.home.title").Compared!.Rows.Single(r => r.Language == "fr").Row.Status);
    }

    [AvaloniaFact]
    public async Task SyncTakesWhatIsIncludedAndLeavesDifferentTextByDefault()
    {
        var (host, vm, main, _) = await Compared();
        using var _host = host;
        host.Dialogs.OnCompareSync = sync =>
        {
            // Text that differs is reviewed, not taken by default.
            Assert.False(sync.Rows.Single(r => r.Key == "common.home.title" && r.Language == "en").Include);
            Assert.True(sync.Rows.Single(r => r.Key == "common.home.save" && r.Language == "id").Include);
            Assert.False(sync.Languages.Single(l => l.Language == "fr").Include);
            return true;
        };

        await vm.SyncFromCompareCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.NotNull(host.Dialogs.LastCompareSync);
        Assert.Equal("Simpan", Value(vm, "common.home.save", "id"));
        Assert.Equal("Batal", Value(vm, "common.home.cancel", "id"));
        Assert.Equal("Cancel", Value(vm, "common.home.cancel", "en"));
        Assert.Equal("Home", Value(vm, "common.home.title", "en"));
        Assert.DoesNotContain(vm.AllTranslation, t => t.Language == "fr");
        Assert.Contains("Batal", File.ReadAllText(Path.Combine(main, "id/common.json")), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task SyncCanAddANewLanguage()
    {
        var (host, vm, main, _) = await Compared();
        using var _host = host;
        host.Dialogs.OnCompareSync = sync =>
        {
            sync.Languages.Single(l => l.Language == "fr").Include = true;
            sync.IncludeAllCommand.Execute(null);
            Assert.Equal(["fr"], sync.NewLanguages);
            return true;
        };

        await vm.SyncFromCompareCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(host.Messages.Shown);
        Assert.Equal("Accueil", Value(vm, "common.home.title", "fr"));
        Assert.Equal("Home page", Value(vm, "common.home.title", "en"));
        Assert.True(File.Exists(Path.Combine(main, "fr/common.json")));
    }

    [AvaloniaFact]
    public async Task CancellingSyncChangesNothing()
    {
        var (host, vm, _, _) = await Compared();
        using var _host = host;
        host.Dialogs.OnCompareSync = _ => false;

        await vm.SyncFromCompareCommand.ExecuteAsync(null);

        Assert.False(vm.IsDirty);
        Assert.DoesNotContain(vm.AllTranslation, t => t.Namespace == "common.home.cancel");
    }

    [AvaloniaFact]
    public async Task TheComparisonReopensWithTheProject()
    {
        var (host, vm, main, _) = await Compared();
        using var _host = host;
        vm.Compare!.Languages.Single(l => l.Language == "id").Selected = "fr";
        Assert.Equal("fr", Manifest(main).Compare!.Languages["id"]);

        var reopened = host.CreateViewModel();
        await reopened.OpenProjectAsync(main);
        await reopened.CompareRestore;

        Assert.True(reopened.IsComparing);
        Assert.Equal("fr", reopened.Compare!.Map["id"]);
        Assert.Equal("Accueil", reopened.PageData.Single(g => g.Namespace == "common.home.title").Compared!.Rows.Single(r => r.Language == "id").Row.ComparedValue);
    }

    [AvaloniaFact]
    public async Task StopComparingForgetsTheFolder()
    {
        var (host, vm, main, _) = await Compared();
        using var _host = host;

        vm.CloseCompareCommand.Execute(null);

        Assert.False(vm.IsComparing);
        Assert.All(vm.PageData, g => Assert.Null(g.Compared));
        Assert.Null(Manifest(main).Compare);
    }

    [AvaloniaFact]
    public async Task AMovedComparedFolderIsReportedNotFatal()
    {
        var (host, vm, main, other) = await Compared();
        using var _host = host;
        Directory.Delete(other, recursive: true);

        var reopened = host.CreateViewModel();
        await reopened.OpenProjectAsync(main);
        await reopened.CompareRestore;

        Assert.True(reopened.HasProject);
        Assert.False(reopened.IsComparing);
        Assert.NotEmpty(reopened.CompareProblem);
    }

    [AvaloniaFact]
    public async Task TheProjectCannotBeComparedWithItself()
    {
        using var host = new TestHost();
        var main = MainProject(host);
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(main);
        host.Dialogs.Folders.Enqueue(main);

        await vm.CompareWithFolderCommand.ExecuteAsync(null);

        Assert.False(vm.IsComparing);
        Assert.Single(host.Messages.Shown);
        Assert.Null(ProjectSettings.LoadFrom(main)?.Compare);
    }

    [AvaloniaFact]
    public async Task DifferentLanguageCodesArePairedByBaseLanguage()
    {
        using var host = new TestHost();
        var main = MainProject(host);
        var other = Write(host, "regional",
            ("en-US/common.json", "{\"home\":{\"title\":\"Home page\"}}"),
            ("id-ID/common.json", "{\"home\":{\"title\":\"Beranda\"}}"));
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(main);
        host.Dialogs.Folders.Enqueue(other);

        await vm.CompareWithFolderCommand.ExecuteAsync(null);

        Assert.Equal("en-US", vm.Compare!.Map["en"]);
        Assert.Equal("id-ID", vm.Compare.Map["id"]);
        Assert.Equal("Home page", vm.PageData.Single(g => g.Namespace == "common.home.title").Compared!.Rows.Single(r => r.Language == "en").Row.ComparedValue);
    }

    [AvaloniaFact]
    public async Task AnI18nextFolderComparesToo()
    {
        using var host = new TestHost();
        var main = Write(host, "app",
            ("package.json", "{\"dependencies\":{\"i18next\":\"^23.0.0\"}}"),
            ("locales/en/translation.json", "{\"hello\":\"Hello\"}"),
            ("locales/id/translation.json", "{\"hello\":\"\"}"));
        var other = Write(host, "pack",
            ("locales/en/translation.json", "{\"hello\":\"Hello\",\"bye\":\"Bye\"}"),
            ("locales/id/translation.json", "{\"hello\":\"Halo\",\"bye\":\"Dah\"}"));
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(main);
        Assert.True(vm.HasProject);
        host.Dialogs.Folders.Enqueue(other);

        await vm.CompareWithFolderCommand.ExecuteAsync(null);
        Assert.Empty(host.Messages.Shown);
        Assert.True(vm.IsComparing);
        host.Dialogs.OnCompareSync = _ => true;
        await vm.SyncFromCompareCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Empty(host.Messages.Shown);
        Assert.Contains(vm.AllTranslation, t => t.Language == "id" && t.Value == "Halo");
        Assert.Contains(vm.AllTranslation, t => t.Language == "id" && t.Value == "Dah");
        Assert.Contains("Dah", string.Concat(Directory.GetFiles(Path.Combine(main, "locales", "id")).Select(File.ReadAllText)), StringComparison.Ordinal);
    }

    /// <summary>APP-09: the compare link is written on its own; other unsaved project settings stay unsaved.</summary>
    [AvaloniaFact]
    public async Task RememberingTheComparisonSavesNothingElse()
    {
        using var host = new TestHost();
        var main = MainProject(host);
        var other = Other(host);
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(main);
        vm.ProjectSettings!.Save();
        vm.ProjectSettings.Description = "Not saved yet";

        host.Dialogs.Folders.Enqueue(other);
        await vm.CompareWithFolderCommand.ExecuteAsync(null);

        Assert.True(vm.IsComparing);
        Assert.NotNull(Manifest(main).Compare);
        Assert.Null(Manifest(main).Description);
        Assert.Equal("Not saved yet", vm.ProjectSettings.Description);
    }

    /// <summary>APP-09: a folder opened without toucan.tproj does not get one just because it is compared.</summary>
    [AvaloniaFact]
    public async Task ComparingAFolderWithoutAProjectFileDoesNotCreateOne()
    {
        using var host = new TestHost();
        var main = MainProject(host);
        var other = Other(host);
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(main);
        File.Delete(Path.Combine(main, "toucan.tproj"));

        host.Dialogs.Folders.Enqueue(other);
        await vm.CompareWithFolderCommand.ExecuteAsync(null);

        Assert.True(vm.IsComparing);
        Assert.False(File.Exists(Path.Combine(main, "toucan.tproj")));
        // Kept in memory, so the next project save writes it.
        Assert.NotNull(vm.ProjectSettings!.Compare);
    }

    /// <summary>APP-09: a project file that cannot be written is reported in the status bar, not thrown.</summary>
    [AvaloniaFact]
    public async Task AnUnwritableProjectFolderIsReportedNotThrown()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses Unix file modes to make the folder read-only.");
        Assert.SkipWhen(Environment.UserName == "root", "root can write to a read-only folder.");
        using var host = new TestHost();
        var main = MainProject(host);
        var other = Other(host);
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(main);
        vm.ProjectSettings!.Save();
        var mode = File.GetUnixFileMode(main);
        File.SetUnixFileMode(main, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            host.Dialogs.Folders.Enqueue(other);
            await vm.CompareWithFolderCommand.ExecuteAsync(null);

            Assert.True(vm.IsComparing);
            Assert.Contains("could not be remembered", vm.StatusText, StringComparison.Ordinal);
            Assert.Null(Manifest(main).Compare);
        }
        finally
        {
            File.SetUnixFileMode(main, mode);
        }
    }
}
