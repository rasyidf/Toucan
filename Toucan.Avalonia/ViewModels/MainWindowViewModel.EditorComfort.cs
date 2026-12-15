using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Toucan.Avalonia.ViewModels;

public sealed class TranslationFocusEventArgs(TranslationItemViewModel item) : EventArgs
{
    public TranslationItemViewModel Item { get; } = item;
}

public sealed record ContributedToolbarAction(string Title, System.Windows.Input.ICommand Command);

public partial class MainWindowViewModel
{
    private readonly Toucan.Core.Plugins.INotificationCenter _notifications;
    public NotificationHistoryViewModel NotificationHistory { get; }
    public IReadOnlyList<ContributedToolbarAction> ContributedToolbarActions => Services.KeybindingService.Registry.Commands
        .Where(c => c.PluginId != null && c.Definition.Placements.HasFlag(Toucan.Plugins.CommandPlacement.Toolbar)
            && Services.KeybindingService.Registry.GetState(c.Id).Availability != Toucan.Plugins.CommandAvailability.Hidden)
        .Select(c => new ContributedToolbarAction(Services.KeybindingService.Registry.GetTitle(c.Id),
            Services.RegistryCommand.For(Services.KeybindingService.Registry, c.Id))).ToList();

    internal void RefreshContributedToolbar() => OnPropertyChanged(nameof(ContributedToolbarActions));

    private void OnNotificationHistoryChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NotificationHistory.Count))
            Services.StatusBarService.Instance.ViewModel?.Notifications.Update(NotificationHistory.Count);
    }

    private void NotifyOutcome(string title, string message, Toucan.Plugins.NotificationSeverity severity,
        string? action = null, string? label = null) => _notifications.Publish("toucan", new Toucan.Plugins.PluginNotification
        { Title = title, Message = message, Severity = severity, ActionCommandId = action, ActionLabel = label });

    private string? _availableUpdateUrl;
    private string? _availableVersion;

    /// <summary>
    /// At startup, at most once a day and when enabled: looks for a newer release on the chosen channel and, if there is one,
    /// offers a download or queues it when the user opted in.
    /// </summary>
    public async Task CheckForUpdatesOnStartupAsync(TimeProvider? time = null, Func<string, string, Task<Services.UpdateCheckResult>>? check = null)
    {
        var now = (time ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        if (!AppOptions.CheckForUpdatesOnStartup || AppOptions.LastUpdateCheckUtc is { } last && now - last < TimeSpan.FromHours(20)) return;
        var result = await (check ?? ((channel, current) => Services.UpdateService.CheckAsync(channel, current)))(Services.UpdateService.EffectiveChannel(AppOptions, Services.UpdateService.CurrentVersion), Services.UpdateService.CurrentVersion);
        if (result.Failed) return;
        AppOptions.LastUpdateCheckUtc = now;
        _preferenceService.Save(AppOptions);
        if (!result.IsNewer) return;
        _availableUpdateUrl = result.Url?.ToString();
        _availableVersion = result.Version;
        var supported = Services.UpdateInstaller.Detect() is not null;
        if (supported && AppOptions.AutoInstallUpdates)
        {
            await DownloadUpdateCommand.ExecuteAsync(null);
            return;
        }
        NotifyOutcome(Locales.Loc.T("Toucan {0} is available").Replace("{0}", result.Version, StringComparison.Ordinal),
            supported ? Locales.Loc.T("Download now to install when Toucan quits.") : Locales.Loc.T("You have {0}. Download the new version from its release page.").Replace("{0}", Services.UpdateService.CurrentVersion, StringComparison.Ordinal),
            Toucan.Plugins.NotificationSeverity.Info, Services.BuiltInCommands.IdFor("Help", "Download Update"), supported ? Locales.Loc.T("Download") : Locales.Loc.T("View release"));
    }

    [RelayCommand]
    private async Task RestartUpdate()
    {
        if (!Services.UpdateInstaller.Ready) return;
        while (Services.UpdateInstaller.AnotherCopy())
        {
            var choice = await _messageService.ChooseAsync(Locales.Loc.T("Close the other copy of Toucan before installing."),
                Locales.Loc.T("Toucan update"), Locales.Loc.T("Try again"), Locales.Loc.T("Cancel"));
            if (choice != Services.ChoiceResult.Primary) return;
        }
        Services.UpdateInstaller.RestartProject = CurrentPath ?? string.Empty;
        _dialogService.Shutdown();
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task DownloadUpdate(CancellationToken ct)
    {
        if (Services.UpdateInstaller.Ready) return;
        if (_availableVersion is null || Services.UpdateInstaller.Detect() is not { } installer)
        {
            Services.PlatformService.OpenUrl(_availableUpdateUrl ?? Services.UpdateService.ReleasesUrl);
            return;
        }
        StatusText = Locales.Loc.T("Downloading and verifying update…");
        NotifyOutcome(Locales.Loc.T("Toucan update"), StatusText, Toucan.Plugins.NotificationSeverity.Info,
            Services.BuiltInCommands.IdFor("Help", "Cancel Update"), Locales.Loc.T("Cancel"));
        var progress = new Progress<(long Bytes, long? Total)>(value =>
        {
            if (DownloadUpdateCommand.IsRunning) StatusText = Services.UpdateInstaller.ProgressText(value);
        });
        var ready = await installer.QueueAsync(_availableVersion, progress, ct);
        StatusText = ready ? Locales.Loc.T("Update ready. Quit Toucan to install.") : installer.Failure ?? Locales.Loc.T("Update download or verification failed.");
        NotifyOutcome(Locales.Loc.T("Toucan update"), StatusText,
            ready ? Toucan.Plugins.NotificationSeverity.Info : Toucan.Plugins.NotificationSeverity.Warning,
            Services.BuiltInCommands.IdFor("Help", ready ? "Restart Update" : "Download Update"), ready ? Locales.Loc.T("Restart and install") : Locales.Loc.T("Retry"));
    }

    [RelayCommand]
    private void ShowIssues() => Toucan.Core.Services.SidePanelRegistry.Instance.Activate("issues");
    public bool WorkflowGuideVisible => !AppOptions.WorkflowGuideDismissed;

    [RelayCommand]
    private void DismissWorkflowGuide()
    {
        AppOptions.WorkflowGuideDismissed = true; _preferenceService.Save(AppOptions);
        OnPropertyChanged(nameof(WorkflowGuideVisible));
    }

    [RelayCommand]
    private void ShowWorkflowGuide()
    {
        AppOptions.WorkflowGuideDismissed = false; _preferenceService.Save(AppOptions);
        OnPropertyChanged(nameof(WorkflowGuideVisible));
    }

    /// <summary>Whether the Start screen shows its tips, until the user dismisses them.</summary>
    public bool StartTipsVisible => !AppOptions.StartTipsDismissed;

    [RelayCommand]
    private void DismissStartTips()
    {
        AppOptions.StartTipsDismissed = true; _preferenceService.Save(AppOptions);
        OnPropertyChanged(nameof(StartTipsVisible));
    }
    public event EventHandler<TranslationFocusEventArgs>? TranslationFocusRequested;

    public string FocusedTextCounts => FocusedTranslationItem is { } item
        ? $"{item.Language} · {item.CharacterCount} {Locales.Loc.T("characters")} · {item.WordCount} {Locales.Loc.T("words")}" : string.Empty;

    public string SuggestionProvenance => FocusedTranslationItem?.HasGhostText == true
        ? Locales.Loc.T("Suggestion from translation memory · Tab to accept") : string.Empty;

    private void RefreshFocusedActions()
    {
        OnPropertyChanged(nameof(FocusedTextCounts));
        OnPropertyChanged(nameof(SuggestionProvenance));
        ApproveAndNextCommand.NotifyCanExecuteChanged();
        AcceptSuggestionCommand.NotifyCanExecuteChanged();
    }

    private void OnFocusedItemPropertyChanged(object? sender, PropertyChangedEventArgs e) => RefreshFocusedActions();

    private bool CanApproveFocused() => !IsAuditMode && ((FocusedEditorMode && FocusedTranslationItem == null && ZenCurrentItem != null) || FocusedTranslationItem is { IsEmpty: false, IsSource: false } item
        && item.Model.Permissions.EditMetadata && AllTranslation.Contains(item.Model));

    [RelayCommand(CanExecute = nameof(CanApproveFocused))]
    private void ApproveAndNext()
    {
        FlushPendingEdits();
        if (!CanApproveFocused()) return;
        if (FocusedTranslationItem == null) { ApproveCurrentCardAndNext(); return; }
        var item = FocusedTranslationItem!;
        ApproveItems([item.Model]);
        if (item.Model.IsApproved) NextPendingTranslation();
    }

    private bool CanAcceptSuggestion() => !IsAuditMode && FocusedTranslationItem is { HasGhostText: true, IsResourceReadOnly: false } item
        && AllTranslation.Contains(item.Model);

    [RelayCommand(CanExecute = nameof(CanAcceptSuggestion))]
    private void AcceptSuggestion()
    {
        if (FocusedTranslationItem is { } item && CanAcceptSuggestion())
        {
            AcceptGhostText(item);
            item.Flush();
            TranslationFocusRequested?.Invoke(this, new(item));
        }
    }

    [RelayCommand]
    private void NextPendingTranslation()
    {
        FlushPendingEdits();
        var language = FocusedTranslationItem?.IsSource == false ? FocusedTranslationItem.Language : null;
        var candidates = PagingController.Data.SelectMany(g => g.AllItems)
            .Where(i => !i.IsSource && !i.IsResourceReadOnly && (language == null || i.Language == language)
                && LanguageVisibilityFilter.All(f => f.Language != i.Language || f.IsVisible)).ToList();
        var index = candidates.IndexOf(FocusedTranslationItem!);
        var next = candidates.Skip(index + 1).Concat(candidates.Take(Math.Max(0, index)))
            .FirstOrDefault(i => !i.IsApproved);
        if (next == null) { StatusText = Locales.Loc.T("No more pending translations in this view."); return; }
        var group = PagingController.Data.First(g => g.AllItems.Contains(next));
        var groupIndex = PagingController.Data.IndexOf(group);
        SelectedGroup = group;
        FocusedIndex = groupIndex;
        if (!FocusedEditorMode && !ZenMode)
        {
            PagingController.GoTo(groupIndex / Math.Max(1, PagingController.PageSize) + 1);
            PagedUpdates();
        }
        FocusedTranslationItem = next;
        TranslationFocusRequested?.Invoke(this, new(next));
    }
}
