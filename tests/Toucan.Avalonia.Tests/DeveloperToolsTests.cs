using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.Views.Dev;
using Toucan.Core.Commands;
using Toucan.Plugins;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>The developer component gallery window and the palette command that opens it.</summary>
public sealed class DeveloperToolsTests
{
    private static void Pump() => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

    [AvaloniaFact]
    public void GalleryCommand_IsHiddenUntilDeveloperToolsAreOn()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        var registry = host.Services.GetRequiredService<ICommandRegistry>();
        BuiltInCommands.Bind(registry, vm);
        var id = BuiltInCommands.IdFor("Developer", "Component Gallery");

        vm.AppOptions.DeveloperTools = false;
        Assert.Equal(CommandAvailability.Hidden, registry.GetState(id).Availability);
        vm.AppOptions.DeveloperTools = true;
        Assert.Equal(CommandAvailability.Available, registry.GetState(id).Availability);
    }

    [AvaloniaFact]
    public void GalleryWindow_SwitchesTheme_OutlinesTargets_AndRestoresTheThemeOnClose()
    {
        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        var restored = false;
        var window = new ComponentGalleryWindow(() => restored = true);
        window.Show();
        Pump();
        try
        {
            var tabs = window.GetVisualDescendants().OfType<TabControl>().Single();
            Assert.Equal(["States", "Live samples"], tabs.Items.OfType<TabItem>().Select(t => (string)t.Header!));
            Assert.Equal(ComponentGallery.Specimens.Count * ComponentGallery.States.Count,
                window.GetVisualDescendants().OfType<Border>().Count(b => !b.IsHitTestVisible && b.Child is not null && b.Parent is Grid));

            var dark = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Dark");
            dark.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
            Assert.Contains("active", dark.Classes);

            var overlays = window.GetVisualDescendants().OfType<HitTargetOverlay>().ToList();
            Assert.All(overlays, o => Assert.False(o.IsVisible));
            window.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Content as string == "Hit targets").IsChecked = true;
            Assert.Contains(overlays, o => o.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
        Assert.Equal(previous, app.RequestedThemeVariant);
        Assert.True(restored);
    }
}
