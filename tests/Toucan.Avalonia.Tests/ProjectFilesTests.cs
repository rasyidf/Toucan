using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Core.Contracts.Services;
using Toucan.Avalonia.ViewModels;
using Toucan.Core.Models;
using Toucan.Plugins;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// A saved project (one with a toucan.tproj) still sees the files in its folder: language and namespace files added
/// after the save open with it, and files deleted since are dropped instead of stopping the project from opening.
/// </summary>
public sealed class ProjectFilesTests
{
    private static void Write(string root, string relative, string content)
    {
        var file = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    /// <summary>Opens <paramref name="root"/>, edits a value and saves, so it has a toucan.tproj; then closes it.</summary>
    private static async Task SaveOnce(TestHost host, string root, string key, string language)
    {
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);
        Assert.True(vm.HasProject);
        Assert.True(vm.ApplyWorkspaceEdit("test", new WorkspaceEdit().SetValue(key, language, "Changed")).Applied);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.True(await vm.TryCloseProjectAsync());
    }

    private static async Task<MainWindowViewModel> Reopen(TestHost host, string root)
    {
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);
        Assert.True(vm.HasProject, string.Join(" | ", host.Messages.Shown));
        return vm;
    }

    [AvaloniaFact]
    public async Task ALanguageFileAddedLaterOpensWithTheProject()
    {
        using var host = new TestHost();
        var root = Path.Combine(host.Root, "flat");
        Write(root, "en.json", "{\"title\":\"Home\"}");
        Write(root, "id.json", "{\"title\":\"Beranda\"}");
        await SaveOnce(host, root, "title", "id");

        Write(root, "fr.json", "{\"title\":\"Accueil\"}");
        var vm = await Reopen(host, root);

        Assert.Contains(vm.AllTranslation, t => t.Language == "fr" && t.Namespace == "title" && t.Value == "Accueil");
    }

    [AvaloniaFact]
    public async Task ANamespaceFileAddedLaterOpensAndSaves()
    {
        using var host = new TestHost();
        var root = Path.Combine(host.Root, "namespaced");
        Write(root, "en/common.json", "{\"title\":\"Home\"}");
        Write(root, "id/common.json", "{\"title\":\"Beranda\"}");
        await SaveOnce(host, root, "common.title", "id");

        Write(root, "en/extra.json", "{\"only\":\"Extra\"}");
        Write(root, "id/extra.json", "{\"only\":\"Tambahan\"}");
        var vm = await Reopen(host, root);

        Assert.Contains(vm.AllTranslation, t => t.Language == "id" && t.Namespace == "extra.only" && t.Value == "Tambahan");
        Assert.True(vm.ApplyWorkspaceEdit("test", new WorkspaceEdit().SetValue("extra.only", "id", "Lain")).Applied);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Empty(host.Messages.Shown);
        Assert.Contains("Lain", File.ReadAllText(Path.Combine(root, "id/extra.json")), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task AnotherPackCopiedInLaterOpensWithTheProject()
    {
        using var host = new TestHost();
        var root = Path.Combine(host.Root, "packs");
        Write(root, "en/common.json", "{\"title\":\"Home\"}");
        Write(root, "id/common.json", "{\"title\":\"Beranda\"}");
        await SaveOnce(host, root, "common.title", "id");

        Write(root, "en-review/common.json", "{\"title\":\"Home page\"}");
        var vm = await Reopen(host, root);

        Assert.Contains(vm.AllTranslation, t => t.Language == "en-review" && t.Namespace == "common.title" && t.Value == "Home page");
    }

    [AvaloniaFact]
    public async Task FilesDeletedSinceTheSaveAreDroppedWithAWarning()
    {
        using var host = new TestHost();
        var root = Path.Combine(host.Root, "deleted");
        Write(root, "en/common.json", "{\"title\":\"Home\"}");
        Write(root, "en/extra.json", "{\"only\":\"Extra\"}");
        Write(root, "id/common.json", "{\"title\":\"Beranda\"}");
        Write(root, "id/extra.json", "{\"only\":\"Tambahan\"}");
        await SaveOnce(host, root, "common.title", "id");
        Assert.True(File.Exists(Path.Combine(root, "toucan.tproj")));

        File.Delete(Path.Combine(root, "en/extra.json"));
        File.Delete(Path.Combine(root, "id/extra.json"));
        var vm = await Reopen(host, root);

        Assert.DoesNotContain(vm.AllTranslation, t => t.Namespace == "extra.only");
        var warning = Assert.Single(host.Messages.Shown);
        Assert.Contains("en/extra.json", warning, StringComparison.Ordinal);
        Assert.True(vm.ApplyWorkspaceEdit("test", new WorkspaceEdit().SetValue("common.title", "en", "Start")).Applied);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Single(host.Messages.Shown);
        Assert.False(File.Exists(Path.Combine(root, "en/extra.json")));
        Assert.DoesNotContain("extra.json", File.ReadAllText(Path.Combine(root, "toucan.tproj")), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task ALanguageAddedToAnI18nextFolderLaterOpensWithTheProject()
    {
        using var host = new TestHost();
        var root = Path.Combine(host.Root, "app");
        Write(root, "locales/en/translation.json", "{\"hello\":\"Hello\"}");
        Write(root, "locales/id/translation.json", "{\"hello\":\"Halo\"}");
        await SaveOnce(host, root, "translation.hello", "id");

        Write(root, "locales/fr/translation.json", "{\"hello\":\"Bonjour\"}");
        var vm = await Reopen(host, root);

        Assert.Contains(vm.AllTranslation, t => t.Language == "fr" && t.Value == "Bonjour");
    }

    [AvaloniaFact]
    public async Task FilesChosenInProjectPropertiesStayChosen()
    {
        using var host = new TestHost();
        var root = Path.Combine(host.Root, "chosen");
        Write(root, "en.json", "{\"title\":\"Home\"}");
        Write(root, "id.json", "{\"title\":\"Beranda\"}");
        await SaveOnce(host, root, "title", "id");
        // The user detaches id.json in Project Properties and saves.
        var first = await Reopen(host, root);
        var settings = first.ProjectSettings!;
        var resources = new ResourceSettingsViewModel(settings, host.Services.GetRequiredService<ITranslationStrategyFactory>(), first.AllTranslation.ToList());
        resources.Resources.Remove(resources.Resources.Single(r => r.RelativePath == "id.json"));
        resources.ApplyDraft();
        settings.Save();
        Assert.True(await first.TryCloseProjectAsync());

        var vm = await Reopen(host, root);

        Assert.DoesNotContain(vm.AllTranslation, t => t.Language == "id");
    }
}
