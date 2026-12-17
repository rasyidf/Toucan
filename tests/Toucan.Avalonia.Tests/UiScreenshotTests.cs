using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Media.Imaging;
using FluentAvalonia.UI.Controls;
using Avalonia.VisualTree;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.ViewModels;
using Toucan.Avalonia.Views;
using Toucan.Avalonia.Views.Dialogs;
using Toucan.Core.Contracts;
using Toucan.Core.Models;
using Toucan.Core.Options;
using Toucan.Core.Plugins;
using Toucan.Plugins;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// Renders every window, panel and dialog headlessly and saves PNGs for visual review.
/// Only writes files when TOUCAN_TEST_SCREENSHOTS names an output folder (see docs/visual-review.md).
/// </summary>
public class UiScreenshotTests
{
    private static readonly string? OutDir = Environment.GetEnvironmentVariable("TOUCAN_TEST_SCREENSHOTS");

    private static void Pump()
    {
        // Resizing schedules another layout pass for responsive menus and side panels.
        // Settle that pass before capturing, rather than recording an intermediate frame.
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private static void Snap(Window window, string name)
    {
        if (string.IsNullOrEmpty(OutDir)) return;
        var theme = window.ActualThemeVariant == ThemeVariant.Dark ? "dark" : "light";
        var folder = Path.Combine(OutDir, theme);
        Directory.CreateDirectory(folder);
        // The title bar fits itself in LayoutUpdated and the menu folds in a queued job, so a resize needs a few layout rounds to settle.
        for (var i = 0; i < 3; i++) { window.UpdateLayout(); Pump(); }
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(folder, name + ".png"));
    }

    private static void CaptureFileMenu(Window window, MenuItem fileMenu)
    {
        fileMenu.IsSubMenuOpen = true;
        Pump();
        Snap(window, "02-file-menu-owner");
        var popupIndex = 0;
        foreach (var popup in window.GetVisualDescendants().OfType<Popup>().Where(p => p.IsOpen && p.Child is not null))
        {
            var child = popup.Child!;
            if (child.Bounds.Width <= 0 || child.Bounds.Height <= 0) continue;
            using var bitmap = new RenderTargetBitmap(new global::Avalonia.PixelSize((int)Math.Ceiling(child.Bounds.Width), (int)Math.Ceiling(child.Bounds.Height)));
            bitmap.Render(child);
            var theme = window.ActualThemeVariant == ThemeVariant.Dark ? "dark" : "light";
            bitmap.Save(Path.Combine(OutDir!, theme, $"02-file-menu-popup-{popupIndex++}.png"));
        }
        Assert.True(popupIndex > 0, "The open File menu must have a captured popup.");
        fileMenu.IsSubMenuOpen = false;
    }

    private static void SnapDialog(Window dialog, string name)
    {
        try
        {
            dialog.Show();
            Pump();
            Assert.Equal(255, Assert.IsAssignableFrom<ISolidColorBrush>(dialog.Background).Color.A);
            Snap(dialog, name);
        }
        finally { dialog.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureWebsiteModes(bool dark)
    {
        if (string.IsNullOrEmpty(OutDir)) return;
        using var host = new TestHost();
        App.RegisterSidePanels();
        var app = global::Avalonia.Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var folder = host.CreateJsonProject("shop-app",
            ("en", """{"checkout.items_count":"You have {{count}} items","checkout.pay_now":"Pay now","checkout.title":"Your order","errors.network":"Check your connection and try again.","nav.home":"Home"}"""),
            ("fr", """{"checkout.items_count":"Vous avez {count} articles","checkout.pay_now":"Payer maintenant","checkout.title":"Votre commande","errors.network":"Vérifiez votre connexion et réessayez.","nav.home":"Accueil"}"""),
            ("id", """{"checkout.items_count":"Ada {{count}} barang","checkout.pay_now":"Bayar sekarang","checkout.title":"Pesanan Anda","errors.network":"","nav.home":"Beranda"}"""));
        var vm = host.CreateViewModel();
        var status = host.Services.GetRequiredService<StatusBarViewModel>();
        var previousStatus = Toucan.Avalonia.Services.StatusBarService.Instance.ViewModel;
        Toucan.Avalonia.Services.StatusBarService.Instance.Register(status);
        var window = new MainWindow(vm, status) { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            await vm.OpenProjectAsync(folder);
            foreach (var item in vm.AllTranslation)
            {
                item.IsApproved = item.Language == "en" || item.Namespace == "nav.home" || (item.Language == "id" && item.Namespace == "checkout.items_count");
                item.LastModifiedUtc = new DateTime(2026, 10, 25, 4, 30, 0, DateTimeKind.Utc);
                if (item.IsApproved) item.ApprovedAtUtc = item.LastModifiedUtc;
                if (item.Namespace == "checkout.items_count") item.Comment = "Keep {{count}} unchanged. Shown in the shopping cart.";
            }
            vm.SelectedGroup = vm.PagingController.Data.First(g => g.AllItems.Any(i => i.Model.Namespace == "checkout.items_count"));
            vm.DismissWorkflowGuideCommand.Execute(null);
            Toucan.Core.Services.SidePanelRegistry.Instance.Activate("inspector");
            foreach (var mode in new[] { EditorMode.Editor, EditorMode.Review, EditorMode.Audit })
            {
                vm.EditorMode = mode;
                vm.SelectedGroup = vm.PagingController.Data.First(g => g.Namespace == "checkout.items_count");
                foreach (var node in vm.CurrentTreeItems) node.IsExpanded = true;
                Pump();
                if (mode == EditorMode.Audit)
                    Assert.All(window.GetVisualDescendants().OfType<TextBox>().Where(box =>
                        box.IsEffectivelyVisible && box.Classes.Contains("translation")), box => Assert.True(box.IsReadOnly));
                if (mode != EditorMode.Audit)
                {
                    var field = window.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(box =>
                        box.IsEffectivelyVisible && box.Classes.Contains("translation") &&
                        box.DataContext is TranslationItemViewModel item && item.Language == "fr");
                    field?.Focus();
                }
                Snap(window, "website-" + mode.ToString().ToLowerInvariant());
            }
        }
        finally
        {
            // A focused editor can leave a pending commit. Let the async project close finish
            // before disposing its services on the UI thread.
            await vm.TryCloseForExitAsync();
            window.Close();
            if (previousStatus != null) Toucan.Avalonia.Services.StatusBarService.Instance.Register(previousStatus);
            else Toucan.Avalonia.Services.StatusBarService.Instance.Unregister();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private async Task CaptureMainWindowAndPanels()
    {
        if (string.IsNullOrEmpty(OutDir)) return;
        using var host = new TestHost();
        App.RegisterSidePanels();
        var folder = host.CreateJsonProject("shots",
            ("en", "{" + string.Join(",", Enumerable.Range(1, 60).Select(i => $"\"k{i:00}.title\": \"Title {i}\"")) + ", \"app.title\": \"My App\"}"),
            ("de", """{"app.title": "Meine App", "buttons.save": "Speichern"}"""),
            ("id", """{"app.title": "Aplikasiku"}"""));
        var vm = host.CreateViewModel();
        // Register the status bar like App does at startup, so it shows the open project's name.
        var status = host.Services.GetRequiredService<StatusBarViewModel>();
        var previousStatus = Toucan.Avalonia.Services.StatusBarService.Instance.ViewModel;
        Toucan.Avalonia.Services.StatusBarService.Instance.Register(status);
        try { await CaptureMainWindowAndPanels(host, vm, folder, status); }
        finally
        {
            if (previousStatus != null) Toucan.Avalonia.Services.StatusBarService.Instance.Register(previousStatus);
            else Toucan.Avalonia.Services.StatusBarService.Instance.Unregister();
        }
    }

    private async Task CaptureMainWindowAndPanels(TestHost host, MainWindowViewModel vm, string folder, StatusBarViewModel status)
    {
        var window = new MainWindow(vm, status) { Width = 1280, Height = 800 };
        window.Show();
        Pump();
        Snap(window, "01-start-screen");
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Snap(window, "01-start-screen-minimum");
        window.Width = 1280;
        window.Height = 800;

        await vm.OpenProjectAsync(folder);
        Pump();
        Snap(window, "02-editor");
        vm.FocusedTranslationItem = vm.PagingController.Data.SelectMany(g => g.AllItems).First(i => !i.IsSource);
        Pump();
        Snap(window, "02-editor-focused-target");
        host.Services.GetRequiredService<INotificationCenter>().Publish("toucan", new PluginNotification
        {
            Title = "Save failed",
            Message = "The file is locked. Your edits remain in the workspace.",
            Severity = NotificationSeverity.Error,
            ActionCommandId = "toucan.file.save",
            ActionLabel = "Retry save"
        });
        SnapDialog(new Window { Content = new Toucan.Avalonia.Views.Panels.NotificationHistoryView { DataContext = vm }, Width = 440, Height = 520 }, "02-notification-history");
        foreach (var mode in new[] { EditorMode.Review, EditorMode.Audit })
        {
            vm.EditorMode = mode;
            Snap(window, "02-mode-" + mode.ToString().ToLowerInvariant());
        }
        vm.EditorMode = EditorMode.Editor;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Snap(window, "02-editor-minimum");
        window.Width = 1280;
        window.Height = 800;

        for (var i = 0; i < 3; i++) { window.UpdateLayout(); Pump(); } // let the menu unfold after the resize before opening a submenu
        // macOS uses the native menu bar, so the in-window File menu only exists on Windows and Linux.
        var fileMenu = window.GetVisualDescendants().OfType<MenuItem>().FirstOrDefault(m => m.Header?.ToString()?.Replace("_", string.Empty, StringComparison.Ordinal) == "File");
        if (fileMenu is not null) CaptureFileMenu(window, fileMenu);
        else Assert.True(Toucan.Avalonia.Services.PlatformService.IsMacOS, "The in-window File menu is missing.");

        foreach (var id in new[] { "search", "issues", "source-code", "explorer", "inspector", "translation-memory", "languages", "machine-translation" })
        {
            Toucan.Core.Services.SidePanelRegistry.Instance.Activate(id);
            Pump();
            Snap(window, "03-panel-" + id);
        }

        if (window.GetVisualDescendants().OfType<Toucan.Avalonia.Views.Components.TranslationCard>().FirstOrDefault()?.DataContext is LanguageGroupViewModel group)
            vm.SelectedGroup = group;
        Toucan.Core.Services.SidePanelRegistry.Instance.Activate("inspector");
        Pump();
        Snap(window, "06-inspector");
        vm.IsDirty = true;
        Pump();
        Snap(window, "09-titlebar-unsaved");
        vm.ToggleCommandPaletteCommand.Execute(null);
        Pump();
        Snap(window, "10-palette-open");
        window.GetVisualDescendants().OfType<TextBox>().First(t => t.Classes.Contains("paletteInput")).Text = "save";
        Pump();
        Snap(window, "11-palette-query");
        vm.IsCommandPaletteOpen = false;
        vm.IsDirty = false;
        Pump();
        vm.ToggleShortcutSheetCommand.Execute(null);
        Pump();
        Snap(window, "12-shortcut-sheet");
        vm.IsShortcutSheetOpen = false;
        if (window.GetVisualDescendants().OfType<Toucan.Avalonia.Views.Components.TranslationCard>().FirstOrDefault()?.DataContext is LanguageGroupViewModel ghostGroup
            && ghostGroup.Translations.LastOrDefault() is { } ghostItem)
        {
            var original = ghostItem.Value;
            ghostItem.Value = string.Empty;
            ghostItem.GhostText = "Suggestion from translation memory";
            Pump();
            Snap(window, "13-ghost-text");
            ghostItem.GhostText = null;
            ghostItem.Value = original;
            Pump();
        }
        vm.ToggleZenModeCommand.Execute(null);
        window.GetVisualDescendants().OfType<Toucan.Avalonia.Views.ZenEditorView>().First().SetTitleBarInset(78);
        Pump();
        Snap(window, "08-zen-mode");
        vm.ToggleZenModeCommand.Execute(null);
        Pump();
        vm.IsMultiSelectMode = true;
        Pump();
        Snap(window, "07-multiselect-toolbar");
        vm.IsMultiSelectMode = false;
        vm.HideNamespaceCommand.Execute("buttons");
        Pump();
        Toucan.Core.Services.SidePanelRegistry.Instance.Activate("explorer");
        Pump();
        var toggle = window.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(t => t.Name == "HiddenToggle");
        Snap(window, "04-hidden-namespaces-collapsed");
        if (toggle is not null) { toggle.IsChecked = true; Snap(window, "05-hidden-namespaces-expanded"); }
        window.Close();
    }

    private sealed class FakeCatalog(IReadOnlyList<BuiltInModuleInfo> modules, params PluginLoadResult[] plugins) : IPluginCatalog
    {
        public IReadOnlyList<PluginLoadResult> Plugins { get; } = plugins;
        public IReadOnlyList<BuiltInModuleInfo> BuiltInModules { get; } = modules;
    }

    /// <summary>Settings → Plugins filled with the TestPlugins fixture in every state a plugin can be in.</summary>
    private static OptionsViewModel PluginsOptions(TestHost host)
    {
        const string hash = "8a2d9b1f0700b11098685a79cc6054541e20d6b302295fc3e4cc3946bb366b1c";
        PluginLoadResult Result(string id, string name, string description, PluginStatus status, PluginTrustState? trust = null, string? error = null, params string[] provides) =>
            new(Path.Combine(host.Root, "plugins", id), status,
                new PluginManifest { Id = id, Name = name, Version = "1.2.0", ApiVersion = "1.0", EntryAssembly = "Toucan.TestPlugins.dll", Author = "Toucan", Description = description },
                error, provides.Length > 0 ? provides : null, hash, Trust: trust);

        var policy = new FilePluginPolicyStore(Path.Combine(host.Root, "policy.json"));
        var catalog = new FakeCatalog(
            host.Services.GetRequiredService<IPluginCatalog>().BuiltInModules,
            Result("toucan.test.format", "Test format", "Reads and writes simple key=value files.", PluginStatus.Loaded, PluginTrustState.Trusted, null, "format:test-fmt", "profile:test-profile"),
            Result("toucan.test.rule", "Test rule", "Flags values equal to \"forbidden\".", PluginStatus.NeedsTrust, PluginTrustState.Untrusted, null, "rule:test.rule"),
            Result("toucan.test.provider", "Test MT", "Fixture machine translation provider.", PluginStatus.NeedsTrust, PluginTrustState.Changed, null, "provider:TestMt"),
            Result("toucan.test.off", "Disabled plugin", "Switched off by the user.", PluginStatus.Disabled),
            Result("toucan.test.bad", "Broken plugin", "Fails during startup.", PluginStatus.Failed, null, "Could not load assembly 'Broken.dll'."));
        var vm = new OptionsViewModel(host.Services.GetRequiredService<IPreferenceService>(), host.Services.GetRequiredService<IProjectDefaultsService>(),
            host.Dialogs, host.Messages, pluginCatalog: catalog, pluginPolicy: policy);
        vm.SelectedPageIndex = OptionsViewModel.PluginsPage;
        return vm;
    }

    private void CaptureDialogs()
    {
        if (string.IsNullOrEmpty(OutDir)) return;
        using var host = new TestHost();
        App.RegisterSidePanels();

        for (var i = 0; i < OptionsViewModel.Pages.Count; i++)
        {
            var vm = host.Services.GetRequiredService<OptionsViewModel>();
            vm.SelectedPageIndex = i;
            SnapDialog(new OptionsDialog(vm), $"10-options-{i:00}-{OptionsViewModel.Pages[i].ToLowerInvariant().Replace(' ', '-').Replace("&", "and")}");
        }

        foreach (var (query, name) in new[] { ("valid", "40-search-valid"), ("lang", "41-search-lang"), ("zzz", "42-search-none") })
        {
            var searchVm = host.Services.GetRequiredService<OptionsViewModel>();
            var searchDialog = new OptionsDialog(searchVm);
            searchDialog.Show();
            Pump();
            searchVm.SearchText = query;
            Snap(searchDialog, name);
            searchDialog.Close();
        }

        SnapDialog(new OptionsDialog(PluginsOptions(host)) { Height = 2400 }, "10-options-12-plugins-populated");

        // Settings → AI with AI turned on and a prompt customized, the prompt editor, and first-run onboarding.
        var prompts = host.Services.GetRequiredService<IPromptLibrary>();
        prompts.Save(AiFeatureIds.Clarity, "My clarity prompt", PromptSource.User);
        var aiOn = host.Services.GetRequiredService<OptionsViewModel>();
        aiOn.Ai!.Enabled = true;
        aiOn.Ai.ApiKey = "sk-ant-example";
        aiOn.SelectedPageIndex = OptionsViewModel.AiPage;
        SnapDialog(new OptionsDialog(aiOn) { Height = 1100 }, "10-options-04-ai-on");
        prompts.Reset(AiFeatureIds.Clarity, PromptSource.User);
        SnapDialog(new PromptEditorDialog(new PromptEditorViewModel(prompts, prompts.GetFeature(AiFeatureIds.Translate)!, host.Root)), "29-prompt-editor");
        var onboarding = host.Services.GetRequiredService<OnboardingViewModel>();
        onboarding.UseAi = true;
        SnapDialog(new OnboardingDialog(onboarding), "29-onboarding");

        SnapDialog(new NewProjectDialog(host.Services.GetRequiredService<NewProjectViewModel>()), "20-new-project");
        SnapDialog(new ImportProjectDialog(new ImportProjectViewModel(host.Services.GetServices<Toucan.Core.Contracts.IFrameworkProfile>(), host.Dialogs)), "21-import-project");
        for (var i = 0; i < ProjectPropertiesViewModel.NavEntries.Count; i++)
        {
            var dialog = new ProjectPropertiesDialog(new ProjectPropertiesViewModel(new ProjectSettings(), host.Dialogs, ["en", "de"]), host.Services.GetRequiredService<Toucan.Core.Services.DictionaryRegistry>(), host.Dialogs);
            dialog.Show();
            Pump();
            dialog.FindControl<ListBox>("Nav")!.SelectedIndex = i;
            Snap(dialog, $"22-project-properties-{i}");
            dialog.Close();
        }
        SnapDialog(new StatisticsDialog(new StatisticsViewModel([])), "23-statistics");
        SnapDialog(new ManageLanguagesDialog(new LanguageManagerViewModel([], "en")), "24-manage-languages");
        var provider = host.Services.GetRequiredService<ProviderSettingsViewModel>();
        provider.UseProject(null);
        SnapDialog(new ProviderSettingsDialog(provider), "25-provider-settings");
        if (provider.Providers.Count > 0)
        {
            provider.Selected = provider.Providers[^1];
            Pump();
            SnapDialog(new ProviderSettingsDialog(provider), "25-provider-settings-selected");
        }
        SnapDialog(new PromptDialog("Rename key", "Enter a new key name", "app.title"), "26-prompt");
        SnapDialog(new PickDialog("Pick language", "Choose one", ["en", "de", "id"], "en"), "27-pick");
        SnapDialog(new LanguagePromptDialog(new LanguagePromptViewModel()), "28-language-prompt");

        var wizard = host.Services.GetRequiredService<NewProjectViewModel>();
        wizard.WizardStep = 1;
        SnapDialog(new NewProjectDialog(wizard), "20-new-project-languages");
        SnapDialog(new NewProjectDialog(host.Services.GetRequiredService<NewProjectViewModel>()) { Height = 520 }, "20-new-project-short");
        var importedFolder = host.CreateJsonProject("import-capture", ("en", """{"app.title":"My app"}"""), ("de", """{"app.title":"Meine App"}"""));
        var importVm = new ImportProjectViewModel(host.Services.GetServices<IFrameworkProfile>(), host.Dialogs) { Folder = importedFolder };
        SnapDialog(new ImportProjectDialog(importVm), "21-import-project-detected");
        SnapDialog(new PreTranslateDialog(new PreTranslateViewModel(["en", "de", "id"], [], primaryLanguage: "en")), "29-pretranslate");
        SnapDialog(new PluginDialogWindow("Plugin dialog", new TextBlock { Text = "Plugin content uses the same opaque surface as built-in dialogs." }, 520, 300), "29-plugin-dialog");
        var compactOptions = host.Services.GetRequiredService<OptionsViewModel>();
        SnapDialog(new OptionsDialog(compactOptions) { Width = 720, Height = 480 }, "10-options-minimum");

        // Send Feedback: empty from the Help menu, after a crash (title and error filled in), and an idea without diagnostics.
        const string Diagnostics = "App: Toucan 1.0.0 (macOS 26.2)\nToucan diagnostics\nCore: 1.0.0\nPlugin API: 1.3\nPlatform: macOS 26.2 (Arm64), .NET 10.0\n\nPlugins\n(none)\n\nError\nSystem.InvalidOperationException: The file is locked.\n   at Toucan.Core.Services.FileService.Save()\n\nLog (last 100 lines)\n2026-12-11T09:00:00.000+07:00 INFO  [Toucan] Toucan 1.0.0 starting\n2026-12-11T09:00:05.000+07:00 ERROR [Toucan.Unhandled] Unhandled exception (Dispatcher)";
        SnapDialog(new FeedbackDialog(new FeedbackViewModel(Diagnostics, "Toucan 1.0.0")), "30-feedback");
        SnapDialog(new FeedbackDialog(new FeedbackViewModel(Diagnostics, "Toucan 1.0.0", "Crash: System.InvalidOperationException: The file is locked.")), "30-feedback-error");
        SnapDialog(new FeedbackDialog(new FeedbackViewModel(Diagnostics, "Toucan 1.0.0") { KindIndex = 1, Summary = "Show plural forms side by side", IncludeDiagnostics = false }), "30-feedback-idea");
        SnapDialog(new FeedbackDialog(new FeedbackViewModel(Diagnostics, "Toucan 1.0.0")) { Width = 560, Height = 600 }, "30-feedback-minimum");
        // A crash GitHub already has an issue for: open, and closed (maybe fixed in a newer version). Both at the minimum size, where space is tightest.
        var issue = new Toucan.Core.Feedback.KnownIssue(42, "[crash-3f9a2b] Crash: System.InvalidOperationException: The file is locked.", new Uri("https://github.com/rasyidf/Toucan/issues/42"), IsOpen: true);
        SnapDialog(new FeedbackDialog(new FeedbackViewModel(Diagnostics, "Toucan 1.0.0", "Crash: System.InvalidOperationException: The file is locked.", signature: "crash-3f9a2b") { KnownIssue = issue }) { Width = 560, Height = 600 }, "30-feedback-known");
        SnapDialog(new FeedbackDialog(new FeedbackViewModel(Diagnostics, "Toucan 1.0.0", "Crash: System.InvalidOperationException: The file is locked.", signature: "crash-3f9a2b") { KnownIssue = issue with { IsOpen = false } }), "30-feedback-known-closed");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureTheme(bool dark)
    {
        if (string.IsNullOrEmpty(OutDir)) return;
        var app = global::Avalonia.Application.Current!;
        var previous = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            CaptureDialogs();
            await CaptureMainWindowAndPanels();
            await CaptureMessageDialogs();
        }
        finally { app.RequestedThemeVariant = previous; }
    }

    private async Task CaptureMessageDialogs()
    {
        using var host = new TestHost();
        App.RegisterSidePanels();
        var window = new MainWindow(host.CreateViewModel(), host.Services.GetRequiredService<StatusBarViewModel>());
        window.Show();
        try
        {
            foreach (var (name, dialog) in new[]
            {
                // Same default buttons as MessageService, so the capture shows the real accent button.
                ("info", new FAContentDialog { Title = "Project saved", Content = "Your translation files have been saved.", CloseButtonText = "OK", DefaultButton = FAContentDialogButton.Close }),
                ("confirm", new FAContentDialog { Title = "Remove key?", Content = "Remove this key from all languages?", PrimaryButtonText = "Remove", CloseButtonText = "Cancel", DefaultButton = FAContentDialogButton.Primary }),
                ("unsaved", new FAContentDialog { Title = "Unsaved changes", Content = "Save your changes before closing this project?", PrimaryButtonText = "Save", SecondaryButtonText = "Don't Save", CloseButtonText = "Cancel", DefaultButton = FAContentDialogButton.Primary }),
                ("crash", new FAContentDialog { Title = "Toucan closed unexpectedly", Content = "Toucan closed unexpectedly last time. Would you like to report it? You can review everything before it is sent.", PrimaryButtonText = "Report…", CloseButtonText = "Not now", DefaultButton = FAContentDialogButton.Primary }),
                ("error", new FAContentDialog { Title = "Unexpected Error", Content = "Something went wrong: The file is locked.\n\nDetails were written to the log.", PrimaryButtonText = "Report…", CloseButtonText = "Close", DefaultButton = FAContentDialogButton.Primary })
            })
            {
                var shown = dialog.ShowAsync(window);
                Pump();
                await Task.Delay(250);
                Snap(window, "50-message-" + name);
                dialog.Hide();
                await shown;
            }
        }
        finally { window.Close(); }
    }
}
