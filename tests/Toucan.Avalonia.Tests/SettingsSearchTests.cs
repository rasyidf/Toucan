using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.ViewModels;
using Toucan.Avalonia.Views.Dialogs;
using Toucan.Avalonia.Views.Panels;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>Searching settings narrows the sidebar, and the Search panel's query box keeps its width in a narrow panel.</summary>
public sealed class SettingsSearchTests
{
    private static void Pump() => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

    [AvaloniaFact]
    public void SettingsSearch_ListsOnlyPagesWithMatches_AndClearingRestoresTheNav()
    {
        using var host = new TestHost();
        var vm = host.Services.GetRequiredService<OptionsViewModel>();
        var dialog = new OptionsDialog(vm);
        dialog.Show();
        Pump();
        var nav = dialog.GetVisualDescendants().OfType<ListBox>().Single(l => l.Classes.Contains("settingsNav"));
        var items = Enumerable.Range(0, OptionsViewModel.NavEntries.Count).Select(i => nav.ContainerFromIndex(i)!).ToList();
        Assert.All(items, i => Assert.True(i.IsVisible));

        vm.SearchText = "valid";
        Pump();
        var matches = Assert.IsAssignableFrom<IReadOnlyList<bool>>(vm.SearchMatches);
        Assert.True(items[vm.PageIndexOf("Validation")].IsVisible);
        Assert.Contains(items, i => !i.IsVisible);
        for (var i = 0; i < items.Count; i++)
            Assert.True(items[i].IsVisible == matches[i], $"nav entry {i} ({OptionsViewModel.NavEntries[i].Title}) disagrees with the search result");
        Assert.Contains("searching", nav.Classes);

        vm.SearchText = string.Empty;
        Pump();
        Assert.All(items, i => Assert.True(i.IsVisible));
        Assert.DoesNotContain("searching", nav.Classes);
        dialog.Close();
    }

    [AvaloniaFact]
    public void SearchPanel_QueryBoxTakesTheFullWidth_WithMatchOptionsOnTheirOwnRow()
    {
        using var host = new TestHost();
        var vm = host.CreateViewModel();
        var panel = new SearchPanel { DataContext = vm };
        var window = new Window { Width = 200, Height = 400, Content = panel };
        window.Show();
        Pump();

        var query = panel.FindControl<TextBox>("QueryBox")!;
        var options = panel.FindControl<DockPanel>("SearchOptions")!;
        Assert.DoesNotContain(query.GetVisualDescendants().OfType<ToggleButton>(), t => t.Classes.Contains("option"));
        Assert.Equal(4, options.GetVisualDescendants().OfType<ToggleButton>().Count(t => t.Classes.Contains("option")));
        Assert.True(options.Bounds.Width >= query.Bounds.Width - 1, "the options row should span the query box");
        Assert.True(query.Bounds.Width > 140, $"query box is only {query.Bounds.Width}px wide in a 200px panel");
        window.Close();
    }
}
