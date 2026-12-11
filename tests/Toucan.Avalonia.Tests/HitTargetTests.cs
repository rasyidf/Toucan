using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.ViewModels;
using Toucan.Avalonia.Views;
using Toucan.Avalonia.Views.Dev;
using Toucan.Avalonia.Views.Dialogs;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// Every clickable control on the real screens (the editor with each side panel, and every Settings page) is at least
/// <see cref="HitTargets.MinimumSize"/> square, the WCAG 2.5.8 minimum; the component gallery's overlay shows the same check.
/// </summary>
public sealed class HitTargetTests
{
    private static void Pump() => global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

    private static readonly string[] Panels = ["explorer", "search", "issues", "source-code", "inspector", "translation-memory", "languages", "machine-translation"];

    [AvaloniaFact]
    public async Task EditorAndSidePanelsMeetTheMinimumHitTarget()
    {
        using var host = new TestHost();
        App.RegisterSidePanels();
        var folder = host.CreateJsonProject("targets",
            ("en", """{"app.title": "My App", "buttons.save": "Save", "buttons.cancel": "Cancel"}"""),
            ("fr", """{"app.title": "Mon Application", "buttons.save": "Enregistrer"}"""));
        var vm = host.CreateViewModel();
        var window = new MainWindow(vm, host.Services.GetRequiredService<StatusBarViewModel>()) { Width = 1280, Height = 800 };
        window.Show();
        await vm.OpenProjectAsync(folder);
        Pump();

        var small = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var id in Panels)
        {
            Toucan.Core.Services.SidePanelRegistry.Instance.Activate(id);
            Pump();
            window.UpdateLayout();
            Collect(window, $"panel {id}", small);
        }
        window.Close();
        Assert.True(small.Count == 0, Report(small));
    }

    [AvaloniaFact]
    public void SettingsPagesMeetTheMinimumHitTarget()
    {
        using var host = new TestHost();
        var vm = host.Services.GetRequiredService<OptionsViewModel>();
        var dialog = new OptionsDialog(vm);
        dialog.Show();
        var small = new SortedSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < OptionsViewModel.Pages.Count; i++)
        {
            vm.SelectedPageIndex = i;
            Pump();
            dialog.UpdateLayout();
            Collect(dialog, $"settings {OptionsViewModel.Pages[i]}", small);
        }
        dialog.Close();
        Assert.True(small.Count == 0, Report(small));
    }

    [AvaloniaFact]
    public void FeedbackDialogMeetsTheMinimumHitTarget()
    {
        var dialog = new FeedbackDialog(new FeedbackViewModel("diag", "Toucan 1.0.0") { Summary = "Title" });
        dialog.Show();
        Pump();
        dialog.UpdateLayout();
        var small = new SortedSet<string>(StringComparer.Ordinal);
        Collect(dialog, "feedback", small);
        dialog.Close();
        Assert.True(small.Count == 0, Report(small));
    }

    private static void Collect(Window window, string where, SortedSet<string> into)
    {
        foreach (var target in HitTargets.Find(window).Where(t => !t.Ok))
            into.Add($"{target.Describe()}  ({where}, in {Owner(target.Control)})");
    }

    /// <summary>The nearest named view or panel around a control, to say where a small target lives.</summary>
    private static string Owner(Control control)
    {
        for (var c = control.Parent as Control; c != null; c = c.Parent as Control)
            if (c is UserControl or Window) return c.GetType().Name;
        return "?";
    }

    private static string Report(SortedSet<string> small) =>
        $"Targets under {HitTargets.MinimumSize}×{HitTargets.MinimumSize}:\n" + string.Join("\n", small);
}
