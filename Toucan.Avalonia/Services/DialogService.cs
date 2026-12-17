using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.ViewModels;
using Toucan.Avalonia.Views.Dialogs;
using Toucan.Core.Contracts;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Models;
using Toucan.Core.Options;

namespace Toucan.Avalonia.Services;

/// <summary>
/// Avalonia implementation of <see cref="IDialogService"/>: storage pickers and modal windows. Every dialog opens
/// through the <see cref="DialogManager"/>, which decides when it may open, which window owns it, and brings an open
/// dialog forward instead of opening it twice.
/// </summary>
public sealed class DialogService(IServiceProvider services, DialogManager dialogs) : IDialogService
{
    /// <summary>The window that owns pickers: the top open dialog, else the main window.</summary>
    private Window Owner => DialogOwner.RequireWindowFor(dialogs.Top, dialogs);

    /// <summary>
    /// Opens a dialog window through the manager. <paramref name="show"/> runs only when the dialog really opens, so a
    /// request for a dialog that is already open builds nothing and gets that dialog's result.
    /// </summary>
    private Task<T> Show<T>(DialogLevel level, string? identity, Func<Window, (Window Dialog, Task<T> Result)> show) =>
        dialogs.ShowAsync(level, identity, owner =>
        {
            var (dialog, result) = show(DialogOwner.RequireWindowFor(owner, dialogs));
            return (new WindowDialogHandle(dialog), result);
        });

    /// <summary>A task dialog with no identity: prompts and plans, which may open more than once.</summary>
    private Task<T> Show<T>(Func<Window, (Window Dialog, Task<T> Result)> show) => Show(DialogLevel.Task, null, show);

    private static async Task<TOut> Then<TIn, TOut>(Task<TIn> result, Func<TIn, TOut> map) => map(await result);

    private static async Task<bool> Closed(Task result)
    {
        await result;
        return true;
    }

    private static async Task<IStorageFolder?> StartFolderAsync(IStorageProvider storage, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var dir = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        return string.IsNullOrEmpty(dir) || !Directory.Exists(dir) ? null : await storage.TryGetFolderFromPathAsync(dir);
    }

    private static List<FilePickerFileType>? ToFileTypes(IReadOnlyList<FileFilter>? filters) =>
        filters?.Select(f => new FilePickerFileType(f.Name) { Patterns = f.Patterns.ToList() }).ToList();

    public async Task<string?> SelectFolderAsync(string? initialPath, string title = "Select Folder")
    {
        var storage = Owner.StorageProvider;
        var result = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            SuggestedStartLocation = await StartFolderAsync(storage, initialPath),
            AllowMultiple = false
        });
        return result.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SelectFileAsync(string? initialPath, string title = "Open File", IReadOnlyList<FileFilter>? filters = null)
    {
        var storage = Owner.StorageProvider;
        var result = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            SuggestedStartLocation = await StartFolderAsync(storage, initialPath),
            AllowMultiple = false,
            FileTypeFilter = ToFileTypes(filters)
        });
        return result.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SaveFileAsync(string? initialPath, string suggestedName, string title = "Save As", IReadOnlyList<FileFilter>? filters = null)
    {
        var storage = Owner.StorageProvider;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            SuggestedStartLocation = await StartFolderAsync(storage, initialPath),
            FileTypeChoices = ToFileTypes(filters),
            ShowOverwritePrompt = true
        });
        return file?.TryGetLocalPath();
    }

    public Task<string?> ShowPromptAsync(string title, string message, string defaultValue = "") =>
        Show(owner => Open(new PromptDialog(title, message, defaultValue), owner));

    public Task<string?> ShowSecretPromptAsync(string title, string message) =>
        Show(owner => Open(new PromptDialog(title, message, secret: true), owner));

    public Task<string?> ShowPickAsync(string title, string message, IReadOnlyList<string> options, string? selected = null) =>
        Show(owner => Open(new PickDialog(title, message, options, selected), owner));

    public Task<string?> ShowLanguagePromptAsync(string title, string message, IEnumerable<TranslationItem>? existingTranslations) =>
        Show(owner => Open(new LanguagePromptDialog(new LanguagePromptViewModel(existingTranslations) { Title = title, Message = message }), owner));

    private static (Window, Task<string?>) Open(Window dialog, Window owner) => (dialog, dialog.ShowDialog<string?>(owner));

    public Task<NewProjectViewModel?> ShowNewProjectAsync(string? frameworkName = null) =>
        Show(DialogLevel.Task, nameof(ShowNewProjectAsync), owner =>
        {
            var vm = services.GetRequiredService<NewProjectViewModel>();
            if (vm.Frameworks.FirstOrDefault(f => string.Equals(f.Name, frameworkName, StringComparison.Ordinal)) is { } framework)
                vm.SelectedFramework = framework;
            var dialog = new NewProjectDialog(vm);
            return (dialog, Then(dialog.ShowDialog<bool>(owner), ok => ok ? vm : null));
        });

    public Task<ImportProjectViewModel?> ShowImportProjectAsync() =>
        Show(DialogLevel.Task, nameof(ShowImportProjectAsync), owner =>
        {
            var vm = new ImportProjectViewModel(services.GetServices<IFrameworkProfile>(), this);
            var dialog = new ImportProjectDialog(vm);
            return (dialog, Then(dialog.ShowDialog<bool>(owner), ok => ok ? vm : null));
        });

    /// <summary>Settings while it is open, so a second request can switch it to the page it asked for.</summary>
    private OptionsViewModel? _openOptions;

    public Task<AppOptions?> ShowOptionsAsync(int startPage = 0)
    {
        var page = Math.Clamp(startPage, 0, OptionsViewModel.Pages.Count - 1);
        // Already open: the manager brings it forward; show the page this request asked for (APP-08).
        if (_openOptions is { } open) open.SelectedPageIndex = page;
        return Show(DialogLevel.Task, nameof(ShowOptionsAsync), owner =>
        {
            var vm = services.GetRequiredService<OptionsViewModel>();
            vm.SelectedPageIndex = page;
            var dialog = new OptionsDialog(vm);
            _openOptions = vm;
            return (dialog, Result(dialog.ShowDialog<bool>(owner)));

            async Task<AppOptions?> Result(Task<bool> shown)
            {
                try
                {
                    if (!await shown) return null;
                    if (vm.RestartRequested)
                        global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                            services.GetRequiredService<MainWindowViewModel>().RestartUpdateCommand.Execute(null));
                    return vm.AppOptions;
                }
                finally { _openOptions = null; }
            }
        });
    }

    public Task<bool> ShowSpreadsheetPreviewAsync(Toucan.Core.Services.SpreadsheetPreview preview) =>
        Show(owner =>
        {
            var dialog = new SpreadsheetPreviewDialog(preview);
            return (dialog, dialog.ShowDialog<bool>(owner));
        });

    public Task<bool> ShowPreTranslateAsync(PreTranslateViewModel vm) =>
        Show(DialogLevel.Task, nameof(ShowPreTranslateAsync), owner =>
        {
            var dialog = new PreTranslateDialog(vm);
            return (dialog, dialog.ShowDialog<bool>(owner));
        });

    // One dialog per project: settings for another project (or none) must not be answered by the open one (APP-08).
    public Task ShowProviderSettingsAsync(string? projectPath = null) =>
        Show(DialogLevel.Task, $"{nameof(ShowProviderSettingsAsync)}:{projectPath}", owner =>
        {
            var vm = services.GetRequiredService<ProviderSettingsViewModel>();
            vm.UseProject(projectPath);
            var dialog = new ProviderSettingsDialog(vm);
            return (dialog, Closed(dialog.ShowDialog(owner)));
        });

    public Task<bool> ShowPromptEditorAsync(PromptEditorViewModel vm) =>
        Show(DialogLevel.Task, nameof(ShowPromptEditorAsync), owner =>
        {
            var dialog = new PromptEditorDialog(vm);
            return (dialog, dialog.ShowDialog<bool>(owner));
        });

    public Task ShowOnboardingAsync() =>
        Show(DialogLevel.Notice, nameof(ShowOnboardingAsync), owner =>
        {
            var dialog = new OnboardingDialog(services.GetRequiredService<OnboardingViewModel>());
            return (dialog, dialog.ShowDialog<bool>(owner));
        });

    public Task<bool> ShowMigrationReportAsync(MigrationReport report, bool canApply) =>
        Show(owner =>
        {
            var dialog = new MigrationReportDialog(report, canApply, this);
            return (dialog, dialog.ShowDialog<bool>(owner));
        });

    public Task<ProjectPropertiesViewModel?> ShowProjectPropertiesAsync(ProjectSettings settings, IEnumerable<string>? discoveredLanguages = null) =>
        Show(DialogLevel.Task, nameof(ShowProjectPropertiesAsync), owner => OpenProjectProperties(settings, discoveredLanguages, owner));

    private (Window, Task<ProjectPropertiesViewModel?>) OpenProjectProperties(ProjectSettings settings, IEnumerable<string>? discoveredLanguages, Window owner)
    {
        var vm = new ProjectPropertiesViewModel(settings, this, discoveredLanguages, services.GetService<IProjectDefaultsService>(),
            services.GetServices<ISaveStrategy>().FirstOrDefault(f => FormatIds.Comparer.Equals(f.FormatId, settings.SaveFormat)));
        vm.PersistOnSave = false;
        if (vm.Format is { } writer)
        {
            var source = services.GetService<Toucan.Core.Services.WorkspaceService>()?.Source;
            var factory = services.GetRequiredService<ITranslationStrategyFactory>();
            vm.SaveMode = Toucan.Core.Services.FormatSaving.ForProject(writer, factory.GetLoadStrategy(writer.FormatId),
                source is not null && Path.GetFullPath(source.Root) == Path.GetFullPath(settings.ProjectPath), settings.ResourceDocuments.Count > 0);
        }
        if (settings.ResourceDocuments.Count > 0)
            vm.ResourceSettings = new ResourceSettingsViewModel(settings, services.GetRequiredService<ITranslationStrategyFactory>(),
                services.GetRequiredService<ITranslationManagementService>().Translations, settings.IsDirty || services.GetRequiredService<ITranslationManagementService>().IsDirty);
        if (services.GetServices<IFrameworkProfile>().FirstOrDefault(p => p.Id == settings.Framework) is IFrameworkFeatures features)
            vm.FrameworkConfiguration = new Toucan.Core.Plugins.FrameworkConfiguration(features.Settings, settings.FrameworkOptions, settings.ProjectPath);
        var dialog = new ProjectPropertiesDialog(vm, services.GetRequiredService<Toucan.Core.Services.DictionaryRegistry>(), this);
        return (dialog, Then(dialog.ShowDialog<bool>(owner), ok => ok ? vm : null));
    }

    public Task<LanguageManagerViewModel?> ShowManageLanguagesAsync(IEnumerable<TranslationItem> allTranslations, string? primaryLanguage = null) =>
        Show(DialogLevel.Task, nameof(ShowManageLanguagesAsync), owner =>
        {
            var vm = new LanguageManagerViewModel(allTranslations, primaryLanguage);
            var dialog = new ManageLanguagesDialog(vm);
            return (dialog, Then(dialog.ShowDialog<bool>(owner), ok => ok ? vm : null));
        });

    public Task<bool> ShowSyncPlanAsync(SyncPlanViewModel vm) =>
        Show(owner =>
        {
            var dialog = new SyncPlanDialog(vm);
            return (dialog, Then(Closed(dialog.ShowDialog(owner)), _ => vm.Confirmed));
        });

    public Task<bool> ShowCompareSyncAsync(CompareSyncViewModel vm) =>
        Show(owner =>
        {
            var dialog = new CompareSyncDialog(vm);
            return (dialog, Then(Closed(dialog.ShowDialog(owner)), _ => vm.Confirmed));
        });

    public Task<SourceConnectionSettings?> ShowAddConnectionAsync(AddConnectionViewModel vm) =>
        Show(DialogLevel.Task, nameof(ShowAddConnectionAsync), owner =>
        {
            var dialog = new AddConnectionDialog(vm);
            return (dialog, Then(Closed(dialog.ShowDialog(owner)), _ => vm.Saved));
        });

    public Task<Toucan.Core.Sources.RemoteProjectResult?> ShowOpenFromServiceAsync(OpenFromServiceViewModel vm) =>
        Show(DialogLevel.Task, nameof(ShowOpenFromServiceAsync), owner =>
        {
            var dialog = new OpenFromServiceDialog(vm);
            return (dialog, Then(Closed(dialog.ShowDialog(owner)), _ => vm.Result));
        });

    public Task ShowAccountsAsync(AccountsViewModel vm) =>
        Show(DialogLevel.Task, nameof(ShowAccountsAsync), owner =>
        {
            var dialog = new AccountsDialog(vm);
            return (dialog, Closed(dialog.ShowDialog(owner)));
        });

    public Task ShowStatisticsAsync(IEnumerable<TranslationItem> translations) =>
        Show(DialogLevel.Task, nameof(ShowStatisticsAsync), owner =>
        {
            var dialog = new StatisticsDialog(new StatisticsViewModel(translations));
            return (dialog, Closed(dialog.ShowDialog(owner)));
        });

    // A report for a crash or error is its own dialog: with Send Feedback already open, Report… opens a second form with
    // the error filled in instead of dropping it (APP-08). The same report asked for twice still opens once.
    public Task ShowFeedbackAsync(FeedbackViewModel vm) =>
        Show(DialogLevel.Task, vm.Signature is null ? nameof(ShowFeedbackAsync) : $"{nameof(ShowFeedbackAsync)}:{vm.Signature}", owner =>
        {
            var dialog = new FeedbackDialog(vm);
            return (dialog, Closed(dialog.ShowDialog(owner)));
        });

    public void Shutdown()
    {
        // Closing the main window runs the unsaved-changes check before the app exits.
        AppWindows.Main?.Close();
    }
}
