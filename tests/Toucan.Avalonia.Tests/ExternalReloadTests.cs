using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.Services;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Models;
using Toucan.Core.Services;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>Files changed outside Toucan while a project is open: the reload, the editor rebuilt from the store, then closing.</summary>
public sealed class ExternalReloadTests
{
    public static TheoryData<string, string, string> Projects => new()
    {
        // name, first file content, changed content (one language file of two)
        { "flat-missing-key", "{\"a\":\"A\",\"b\":\"B\"}", "{\"a\":\"A2\",\"b\":\"B\",\"c\":\"C\"}" },
        { "flat-nested", "{\"x\":{\"a\":\"A\"},\"b\":\"B\"}", "{\"x\":{\"a\":\"A2\",\"n\":\"N\"},\"b\":\"B\"}" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Projects))]
    public async Task AReloadAfterAnExternalChangeKeepsTheProjectClosable(string name, string en, string changed)
    {
        using var host = new TestHost();
        var root = host.CreateJsonProject(name, ("en", en), ("fr", "{\"a\":\"Fa\"}"));
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);
        var lifecycle = (ProjectLifecycleService)host.Services.GetRequiredService<IProjectLifecycleService>();
        // As the app does: reloads run on the UI thread and the editor is rebuilt from the store after each.
        lifecycle.SetUiDispatcher(async work =>
        {
            await work();
            if (vm.HasProject) vm.LoadFromStore(vm.CurrentPath);
        });

        await File.WriteAllTextAsync(Path.Combine(root, "en.json"), changed, TestContext.Current.CancellationToken);
        var watcher = (FileWatcherService)host.Services.GetRequiredService<IFileWatcherService>();
        watcher.RaiseFilesChanged(new(root, watcher.GetChanges(), watcher.WatchGeneration));
        for (var i = 0; i < 40; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Assert.Contains(host.Services.GetRequiredService<ITranslationManagementService>().Translations, t => t.Language == "en" && t.Value == "A2");
        Assert.True(await vm.TryCloseProjectAsync());
    }

    [AvaloniaFact]
    public async Task AFolderHoldingSeveralProjectsIsRefusedAndNothingStaysHalfOpen()
    {
        using var host = new TestHost();
        var root = Path.Combine(host.Root, "dev");
        foreach (var project in new[] { "app-one", "app-two" })
        {
            Directory.CreateDirectory(Path.Combine(root, project, "locales"));
            File.WriteAllText(Path.Combine(root, project, "locales", "en.json"), "{\"title\":\"Hello\",\"save\":\"Save\"}");
            File.WriteAllText(Path.Combine(root, project, "locales", "fr.json"), "{\"title\":\"Bonjour\"}");
        }
        var vm = host.CreateViewModel();
        var lifecycle = host.Services.GetRequiredService<IProjectLifecycleService>();

        await vm.OpenProjectAsync(root);

        var message = Assert.Single(host.Messages.Shown);
        Assert.Contains("open each project's own folder", message, StringComparison.Ordinal);
        Assert.Contains("app-one/locales/", message, StringComparison.Ordinal);
        Assert.False(lifecycle.IsProjectOpen);
        Assert.False(vm.HasProject);
        Assert.True(await vm.TryCloseForExitAsync());
        Assert.Empty(host.Messages.Confirmations);
    }

    [AvaloniaFact]
    public async Task ARepeatedKeyAppearingOnDiskKeepsTheOpenProjectAndItStaysClosable()
    {
        using var host = new TestHost();
        var root = Path.Combine(host.Root, "dev");
        static void Project(string folder)
        {
            Directory.CreateDirectory(Path.Combine(folder, "locales"));
            File.WriteAllText(Path.Combine(folder, "locales", "en.json"), "{\"title\":\"Hello\"}");
            File.WriteAllText(Path.Combine(folder, "locales", "fr.json"), "{\"title\":\"Bonjour\"}");
        }
        Project(Path.Combine(root, "app-one"));
        var vm = host.CreateViewModel();
        await vm.OpenProjectAsync(root);
        Assert.True(vm.HasProject);
        var lifecycle = (ProjectLifecycleService)host.Services.GetRequiredService<IProjectLifecycleService>();
        lifecycle.SetUiDispatcher(async work =>
        {
            await work();
            if (vm.HasProject) vm.LoadFromStore(vm.CurrentPath);
        });
        var before = host.Services.GetRequiredService<ITranslationManagementService>().Translations.Count;

        // Another copy of the project lands inside it: the same keys again.
        Project(Path.Combine(root, "app-two"));
        var watcher = (FileWatcherService)host.Services.GetRequiredService<IFileWatcherService>();
        watcher.RaiseFilesChanged(new(root, watcher.GetChanges(), watcher.WatchGeneration));
        for (var i = 0; i < 40; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal(before, host.Services.GetRequiredService<ITranslationManagementService>().Translations.Count);
        Assert.True(await vm.TryCloseProjectAsync());
    }
}
