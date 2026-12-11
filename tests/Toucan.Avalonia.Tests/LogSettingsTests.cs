using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.ViewModels;
using Toucan.Core.Contracts;
using Toucan.Core.Options;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>Settings → Integration → Log folder limit.</summary>
public sealed class LogSettingsTests
{
    [Fact]
    public void TheLimitDefaultsToTwentyMegabytesAndStaysInRange()
    {
        Assert.Equal(20L * 1024 * 1024, AppLogging.FolderLimitBytes(new AppOptions()));
        Assert.Equal(20L * 1024 * 1024, AppLogging.FolderLimitBytes(null));
        Assert.Equal(5L * 1024 * 1024, AppLogging.FolderLimitBytes(new AppOptions { LogFolderLimitMegabytes = 0 }));
        Assert.Equal(1000L * 1024 * 1024, AppLogging.FolderLimitBytes(new AppOptions { LogFolderLimitMegabytes = 50_000 }));
        Assert.Equal(100L * 1024 * 1024, AppLogging.FolderLimitBytes(new AppOptions { LogFolderLimitMegabytes = 100 }));
    }

    [AvaloniaFact]
    public void TheSettingIsSavedWithinRange()
    {
        using var host = new TestHost();
        var prefs = host.Services.GetRequiredService<IPreferenceService>();
        var vm = new OptionsViewModel(prefs, host.Services.GetRequiredService<IProjectDefaultsService>(), host.Dialogs, host.Messages);
        Assert.Equal(20m, vm.LogFolderLimitMegabytes);

        vm.LogFolderLimitMegabytes = 2;
        vm.SaveCommand.Execute(null);
        Assert.Equal(5, vm.AppOptions.LogFolderLimitMegabytes);

        vm.LogFolderLimitMegabytes = 60;
        vm.SaveCommand.Execute(null);
        Assert.Equal(60, vm.AppOptions.LogFolderLimitMegabytes);
    }
}
