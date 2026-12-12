using Toucan.Core.Services.Validation;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toucan.Avalonia.Services;
using Toucan.Core.Contracts;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Models;
using Toucan.Core.Services;
using Toucan.Extensions;

namespace Toucan.Avalonia.ViewModels;

/// <summary>A suggestion row in the inspector (translation memory or similar key).</summary>
public sealed record SuggestionItem(string Label, string Text, string Detail);

/// <summary>A language row in the inspector's key details.</summary>
public sealed record KeyLanguageStatus(string Language, string Status, string Value);

/// <summary>Machine translation, validation, analysis, source code scanning, translation memory, and the inspector.</summary>
public partial class MainWindowViewModel
{
    // ───────────────────────── Pre-translation ─────────────────────────

    [RelayCommand]
    private async Task PreTranslateBulk()
    {
        if (AllTranslation.Count == 0)
        {
            await _messageService.ShowMessageAsync("Open a project first.", "Pre-translate");
            return;
        }
        FlushPendingEdits();
        await RunPreTranslateDialog(AllTranslation.ForParse().ToList());
    }

    private async Task RunPreTranslateDialog(List<TranslationItem> items, bool overwrite = false)
    {
        if (IsAuditMode) return;
        var revision = _workspaceRevision;
        var settings = ProjectSettings;
        var stagedItems = items.Select(i => ResourceEntryOperations.Copy(i)).ToList();
        var vm = new PreTranslateViewModel(OrderedLanguages(), stagedItems, _pretranslationService, _dialogService, _providerSettingsService, CurrentPath, PrimaryLanguage,
            UsableProviderNames(), ResolveProvider(), settings);
        vm.OverwriteExisting = overwrite;
        var committed = await _dialogService.ShowPreTranslateAsync(vm);
        RememberProvider(vm.SelectedProvider);
        if (!committed || vm.AppliedCount == 0) return;

        if (IsAuditMode || revision != _workspaceRevision || !ReferenceEquals(settings, ProjectSettings))
        { StatusText = "The workspace changed. Run a new translation preview."; return; }
        var before = CaptureEntries(items);
        var applied = new List<TranslationItem>();
        foreach (var staged in vm.AppliedItems)
        {
            var index = stagedItems.IndexOf(staged);
            if (index < 0 || !items[index].Permissions.EditValues) continue;
            var item = items[index];
            item.Value = staged.Value; item.ChangeType = staged.ChangeType; item.LastModifiedUtc = staged.LastModifiedUtc;
            Toucan.Core.Services.ReviewTracker.Invalidate(item); applied.Add(item);
        }
        if (RecordEntryChanges(before) == 0) return;
        NotifyBulkValueChanges(applied);
        UpdateSummaryInfo();
        foreach (var t in PagingController.Data.SelectMany(g => g.AllItems)) t.Refresh();
        StatusText = $"Pre-translation applied to {vm.AppliedCount} value(s).";
    }

    /// <summary>Fills empty values of the given items with the last-used provider, without a preview.</summary>
    private async Task QuickTranslateAsync(List<TranslationItem> targets, string description)
    {
        if (IsAuditMode) return;
        FlushPendingEdits();
        var revision = _workspaceRevision;
        var settings = ProjectSettings;
        var missing = targets.Where(t => t.Permissions.EditValues && string.IsNullOrEmpty(t.Value) && !string.IsNullOrWhiteSpace(t.Namespace)).ToList();
        if (missing.Count == 0)
        {
            StatusText = $"{description}: nothing to translate.";
            return;
        }

        var provider = ResolveProvider();
        IsLoading = true;
        StatusText = $"Translating {missing.Count} value(s) with {provider}…";
        try
        {
            var request = new PretranslationRequest
            {
                Provider = provider,
                Items = missing,
                ContextItems = AllTranslation,
                Options = new PretranslationOptions
                {
                    PreviewOnly = true,
                    ProviderOptions = ProviderOptionsBuilder.Build(provider, _providerSettingsService, CurrentPath, ProjectSettings, AllTranslation)
                }
            };
            var result = await Task.Run(() => _pretranslationService.PreTranslateAsync(request));

            if (IsAuditMode || revision != _workspaceRevision || !ReferenceEquals(settings, ProjectSettings))
            { StatusText = "The workspace changed. Translation results were not applied."; return; }
            var before = CaptureEntries(missing);

            var applied = new List<TranslationItem>();
            foreach (var r in result.Items.Where(r => r.Succeeded && !string.IsNullOrEmpty(r.TranslatedValue)))
            {
                var item = missing.FirstOrDefault(i => i.Namespace == r.Namespace && i.Language == r.Language);
                if (item == null) continue;
                item.Value = r.TranslatedValue!;
                item.ChangeType = ChangeType.Suggestion;
                item.LastModifiedUtc = DateTime.UtcNow;
                Toucan.Core.Services.ReviewTracker.Invalidate(item);
                applied.Add(item);
            }

            if (RecordEntryChanges(before) > 0) NotifyBulkValueChanges(applied);
            foreach (var t in PagingController.Data.SelectMany(g => g.AllItems)) t.Refresh();
            UpdateSummaryInfo();

            var failed = result.Items.FirstOrDefault(r => !r.Succeeded);
            StatusText = failed != null && applied.Count == 0
                ? $"Translation failed: {failed.ErrorMessage}"
                : $"{description}: translated {applied.Count} of {missing.Count} value(s) with {provider}.";
            RecordTranslationRun(StatusText, result.Items);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or ArgumentException or NotSupportedException or TaskCanceledException)
        {
            await _messageService.ShowMessageAsync($"{_errors.Note(ex, "Translation failed")}\n\nCheck the provider settings (Settings → Translation Providers).", "Translate");
        }
        finally
        {
            IsLoading = false;
        }
    }

    internal Task TranslateKeyAsync(string ns) =>
        QuickTranslateAsync((HasDocumentNavigation ? ItemsForEditorKey(ns) : AllTranslation.Where(t => t.Namespace == ns || (PluralService.IsPluralKey(t.Namespace) && PluralService.GetBaseKey(t.Namespace) == ns))).ToList(), $"Key {ns}");

    [RelayCommand]
    private Task TranslateSelectedKey()
    {
        var ns = SelectedGroup?.Namespace ?? SelectedNode?.Namespace;
        return string.IsNullOrEmpty(ns) ? _messageService.ShowMessageAsync("Select a key first.", "Translate") : TranslateKeyAsync(ns);
    }

    [RelayCommand]
    private Task PreTranslateLanguage(SummaryItem? item) =>
        item == null ? Task.CompletedTask : QuickTranslateAsync(AllTranslation.Where(t => t.Language == item.Language).ToList(), item.Language);

    [RelayCommand]
    private Task PreTranslateVisible() =>
        QuickTranslateAsync(PagingController.Data.SelectMany(g => g.AllItems).Select(i => i.Model).ToList(), "Current view");

    [RelayCommand]
    private async Task ApproveAllForLanguage(SummaryItem? item)
    {
        if (item == null) return;
        var items = AllTranslation.Where(t => t.Language == item.Language && !string.IsNullOrEmpty(t.Value) && !t.IsApproved).ToList();
        if (items.Count == 0)
        {
            await _messageService.ShowMessageAsync("Nothing to approve.", "Approve All");
            return;
        }
        if (!await _messageService.ConfirmAsync($"Approve {items.Count} translated item(s) for '{item.Language}'?", "Approve All", "Approve", "Cancel")) return;
        ApproveItems(items);
    }

    [RelayCommand]
    private void ApproveVisible() =>
        ApproveItems(PagingController.Data.SelectMany(g => g.AllItems).Select(i => i.Model).Where(t => !string.IsNullOrEmpty(t.Value) && !t.IsApproved).ToList());

    /// <summary>
    /// Strict validation policy for approval (<see cref="ProjectSettings.RequireValidForApproval"/>): a translation with
    /// validation errors cannot be approved. Saving is never affected.
    /// </summary>
    internal bool CanApprove(TranslationItem item) => ApprovalBlockers([item]).Count == 0;

    private List<TranslationItem> ApprovalBlockers(IReadOnlyCollection<TranslationItem> items)
    {
        if (items.Count == 0) return [];
        var blocked = Workspace.ApprovalBlockers(items).ToList();
        if (blocked.Count > 0)
            StatusText = blocked.Count == 1
                ? $"Not approved: {blocked[0].Namespace} [{blocked[0].Language}] has validation errors."
                : $"Not approved: {blocked.Count} item(s) have validation errors.";
        return blocked;
    }

    private void ApproveItems(List<TranslationItem> items) => ApproveItems(items, null);

    private void ApproveItems(List<TranslationItem> items, string? comment)
    {
        if (IsAuditMode) return;
        if (items.Count == 0) return;
        var blocked = ApprovalBlockers(items);
        if (blocked.Count > 0)
        {
            items = items.Except(blocked).ToList();
            if (items.Count == 0) return;
        }
        FlushPendingEdits();
        var before = CaptureEntries(items);
        foreach (var t in items)
        {
            Toucan.Core.Services.ReviewTracker.Approve(t, AllTranslation.FirstOrDefault(s => s.Namespace == t.Namespace && s.Language == PrimaryLanguage)?.Value);
            ReviewHistory.Record(ReviewAction.Approved, t, comment);
        }
        if (RecordEntryChanges(before) == 0) return;
        NotifyBulkValueChanges(items);
        foreach (var t in PagingController.Data.SelectMany(g => g.AllItems)) t.Refresh();
        UpdateSummaryInfo();
        StatusText = $"Approved {items.Count} item(s)." + (blocked.Count > 0 ? $" Skipped {blocked.Count} with validation errors." : string.Empty);
    }

    [RelayCommand]
    private Task GenerateStatisticsBulk() =>
        _dialogService.ShowStatisticsAsync(AllTranslation.Where(t => !IsNamespaceHidden(t.Namespace)));

    // ───────────────────────── Validation ─────────────────────────

    public ObservableCollection<ValidationIssueItem> ValidationIssues { get; } = [];
    public bool HasValidationIssues => ValidationIssues.Count > 0;
    public DateTimeOffset? ValidationLastChecked { get; private set; }
    public string ValidationSummary => ValidationLastChecked == null
        ? Locales.Loc.T("Not checked yet. Run validation to check this project.")
        : ValidationIssues.Count == 0 ? Locales.Loc.T("No issues found.")
        : $"{ValidationIssues.Count(i => i.Severity == ValidationSeverity.Error)} error(s), {ValidationIssues.Count(i => i.Severity == ValidationSeverity.Warning)} warning(s), {ValidationIssues.Count(i => i.Severity == ValidationSeverity.Info)} info";

    [RelayCommand]
    private void RunValidation()
    {
        if (AllTranslation.Count == 0 || ProjectSettings == null) return;
        FlushPendingEdits();

        var settings = ProjectSettings;
        var originalPrimary = settings.PrimaryLanguage;
        settings.PrimaryLanguage = PrimaryLanguage;
        try
        {
            ShowValidationResults(_validationPipeline.RunAll(new ProjectValidationContext { Project = ProjectSettings, Items = AllTranslation, PrimaryLanguage = settings.PrimaryLanguage }).ToList());
        }
        finally
        {
            settings.PrimaryLanguage = originalPrimary;
        }
        SidePanelRegistry.Instance.Activate("issues");
        StatusText = ValidationIssues.Count == 0 ? "All validations passed." : ValidationSummary;
        NotifyOutcome(Locales.Loc.T("Validation complete"), ValidationSummary,
            ValidationIssues.Count == 0 ? Toucan.Plugins.NotificationSeverity.Success : Toucan.Plugins.NotificationSeverity.Warning,
            "toucan.view.show-issues", Locales.Loc.T("Show issues"));
    }

    private void ShowValidationResults(IEnumerable<ValidationResult> results)
    {
        ValidationLastChecked = DateTimeOffset.Now;
        OnPropertyChanged(nameof(ValidationLastChecked));
        ValidationIssues.Clear();
        foreach (var r in results.OrderBy(r => r.Severity).ThenBy(r => r.Namespace, StringComparer.Ordinal))
        {
            ValidationIssues.Add(new ValidationIssueItem(r.Namespace ?? r.RuleId, string.IsNullOrEmpty(r.Language) ? r.Message : $"[{r.Language}] {r.Message}",
                r.Severity, r.Namespace, r.Language, r.SuggestedFix, r.RuleId));
        }
        OnValidationIssuesChanged();
    }

    private void OnValidationIssuesChanged()
    {
        OnPropertyChanged(nameof(HasValidationIssues));
        OnPropertyChanged(nameof(ValidationSummary));
        UpdateSummaryInfo();
    }

    [RelayCommand]
    private void DismissIssue(ValidationIssueItem? issue)
    {
        if (issue != null && ValidationIssues.Remove(issue)) OnValidationIssuesChanged();
    }

    [RelayCommand]
    private void DismissAllIssues()
    {
        ValidationIssues.Clear();
        OnValidationIssuesChanged();
    }

    [RelayCommand]
    private void ApplyFix(ValidationIssueItem? issue)
    {
        if (issue?.SuggestedFix == null || issue.Namespace == null) return;
        if (HasDocumentNavigation && AllTranslation.Where(t => t.Namespace == issue.Namespace).Select(Workspace.GetProjectionEntryId).Distinct().Count() > 1)
        {
            StatusText = "This issue has an ambiguous key; edit the selected entry directly.";
            return;
        }
        var target = AllTranslation.FirstOrDefault(t => t.Namespace == issue.Namespace && t.Language == issue.Language);
        if (target == null) return;

        if (IsAuditMode || !target.Permissions.EditValues) return;
        FlushPendingEdits();
        if (issue.ExpectedValue is { } expected && target.Value != expected ||
            issue.ExpectedSource is { } source && AllTranslation.FirstOrDefault(i => i.Namespace == issue.Namespace && i.Language == PrimaryLanguage)?.Value != source)
        { StatusText = "The text changed. Run analysis again before applying this finding."; return; }
        var before = CaptureEntries([target]);
        target.Value = issue.SuggestedFix;
        Toucan.Core.Services.ReviewTracker.Invalidate(target);
        RecordEntryChanges(before);
        NotifyBulkValueChanges([target]);
        foreach (var t in PagingController.Data.SelectMany(g => g.AllItems).Where(t => ReferenceEquals(t.Model, target))) t.Refresh();
        ValidationIssues.Remove(issue);
        OnValidationIssuesChanged();
    }

    [RelayCommand]
    private void RevealIssue(ValidationIssueItem? issue)
    {
        if (issue?.Namespace is not { } key) return;
        RevealKey(key);
        var item = PagingController.PageData.SelectMany(g => g.AllItems).FirstOrDefault(i => i.Namespace == key && i.Language == issue.Language);
        if (item is not null) { FocusedTranslationItem = item; TranslationFocusRequested?.Invoke(this, new(item)); }
    }

    // ───────────────────────── Plural & gender forms ─────────────────────────

    [RelayCommand]
    private void GeneratePluralForms() => GenerateForms("plural", PluralService.GetBaseKey, PluralService.GenerateMissingForms);

    [RelayCommand]
    private void GenerateGenderForms() => GenerateForms("gender", GenderService.GetBaseKey, GenderService.GenerateMissingForms);

    private void GenerateForms(string kind, Func<string, string> baseKeyOf, Func<string, string, IEnumerable<TranslationItem>, List<TranslationItem>> generate)
    {
        var ns = SelectedGroup?.Namespace ?? SelectedNode?.Namespace;
        if (string.IsNullOrEmpty(ns)) return;

        var baseKey = baseKeyOf(ns);
        var added = new List<TranslationItem>();
        foreach (var lang in ProjectLanguages())
        {
            var missing = generate(baseKey, lang, AllTranslation);
            AllTranslation.AddRange(missing);
            added.AddRange(missing);
        }

        if (added.Count > 0)
        {
            MarkStructureChanged(added.Select(a => a.Namespace));
            RefreshTree();
            UpdateSummaryInfo();
            Search(baseKey, true);
        }
        StatusText = added.Count > 0 ? $"Generated {added.Count} {kind} forms for '{baseKey}'." : $"All {kind} forms already exist.";
    }

    // ───────────────────────── Source code ─────────────────────────

    [ObservableProperty] private bool sourceCodeScanned;
    [ObservableProperty] private string sourceCodeStatus = "Scan your source code to find where keys are used.";
    [ObservableProperty] private bool isScanning;

    public ObservableCollection<KeyUsage> SourceCodeUsages { get; } = [];
    public ObservableCollection<string> UndefinedKeys { get; } = [];

    private CancellationTokenSource? _sourceScanCancellation;
    public ObservableCollection<SourceScanDiagnostic> SourceScanDiagnostics { get; } = [];
    public bool CanClassifyUnusedSourceKeys => (_sourceCodeService as IProjectSourceCodeService)?.LastScan?.CanClassifyUnused == true;
    [RelayCommand]
    private void CancelSourceScan() => _sourceScanCancellation?.Cancel();

    [RelayCommand]
    private async Task ScanSourceCode()
    {
        if (!HasProject || IsScanning) return;
        var roots = ProjectSettings?.SourceRoots is { Count: > 0 } r ? r : [];
        var scanPath = roots.Count > 0 ? Path.GetFullPath(Path.Combine(CurrentPath, roots[0])) : CurrentPath;

        var activeProject = ProjectSettings;
        using var cancellation = new CancellationTokenSource();
        _sourceScanCancellation = cancellation;
        IsScanning = true;
        StatusText = "Scanning source code…";
        try
        {
            SourceCodeScanResult result;
            SourceScanDiagnostics.Clear();
            if (_sourceCodeService is IProjectSourceCodeService projectScanner)
            {
                var resourceKeys = AllTranslation.GroupBy(i => (i.Identity?.Package ?? "main", Key: i.Identity == null ? i.Namespace : ResourceEntryOperations.Selector(i.Identity.Path), i.Namespace))
                    .Select(g => new SourceScanKey(g.Key.Item1, g.Key.Key, g.Key.Namespace, g.First().Identity?.KeyToken ?? "")).ToList();
                var scanned = await projectScanner.ScanAsync(new(CurrentPath, ProjectSettings?.Framework, ProjectSettings?.FrameworkOptions,
                    AllTranslation.Select(i => i.Identity?.Package ?? "main").Distinct().ToList(), Includes: ProjectSettings?.ScanIncludes, Excludes: ProjectSettings?.ExcludedDirectories,
                    Extensions: ProjectSettings?.ScanExtensions, SourceRoots: roots, ResourceKeys: resourceKeys), cancellation.Token);
                if (!ReferenceEquals(activeProject, ProjectSettings)) return;
                foreach (var diagnostic in scanned.Diagnostics) SourceScanDiagnostics.Add(diagnostic);
                result = new()
                {
                    FilesScanned = scanned.FilesScanned,
                    KeysFound = scanned.References.Select(r => (r.Package, r.Key)).Distinct().Count(),
                    TotalUsages = scanned.References.Count,
                    Duration = scanned.Duration
                };
            }
            else result = await _sourceCodeService.ScanAsync(scanPath, cancellation.Token);
            OnPropertyChanged(nameof(CanClassifyUnusedSourceKeys));
            SourceCodeScanned = true;
            SourceCodeStatus = string.Create(CultureInfo.CurrentCulture,
                $"{result.KeysFound} keys in {result.FilesScanned} files ({result.Duration.TotalSeconds:F1}s) Â· {Path.GetFileName(scanPath)}");
            if ((_sourceCodeService as IProjectSourceCodeService)?.LastScan is { } scan) SourceCodeStatus += scan.Cancelled ? " Â· cancelled" : scan.Complete ? " Â· complete" : " Â· partial";
            if (!CanClassifyUnusedSourceKeys) SourceCodeStatus += $" Â· {SourceScanDiagnostics.Count} unresolved/diagnostic finding(s); unused-key classification disabled.";
            StatusText = SourceCodeStatus;

            SourceCodeUsages.Clear();
            foreach (var key in _sourceCodeService.GetAllKeys().OrderBy(k => k, StringComparer.Ordinal))
                foreach (var usage in _sourceCodeService.FindUsages(key))
                    SourceCodeUsages.Add(usage);

            UndefinedKeys.Clear();
            foreach (var k in _sourceCodeService.GetUndefinedKeys(AllTranslation.ToNamespaces()).OrderBy(k => k, StringComparer.Ordinal))
                UndefinedKeys.Add(k);
            RefreshInspector();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            SourceCodeStatus = _errors.Note(ex, "Scan failed");
        }
        finally
        {
            if (ReferenceEquals(_sourceScanCancellation, cancellation)) { _sourceScanCancellation = null; IsScanning = false; }
        }
    }

    [RelayCommand]
    private async Task SelectSourceRoot()
    {
        if (!HasProject || ProjectSettings == null) return;
        var selected = await _dialogService.SelectFolderAsync(CurrentPath, "Source Code Folder");
        if (string.IsNullOrEmpty(selected)) return;
        ProjectSettings.SourceRoots = [Path.GetRelativePath(CurrentPath, selected)];
        ProjectSettings.Save();
        await ScanSourceCode();
    }

    [RelayCommand]
    private void FilterUsedKeys()
    {
        if (!_sourceCodeService.HasScanData) return;
        FilteredBySourceUsage = "used";
        Search(SearchText, true);
    }

    [RelayCommand]
    private void FilterUnusedKeys()
    {
        if (!_sourceCodeService.HasScanData || !CanClassifyUnusedSourceKeys) return;
        FilteredBySourceUsage = "unused";
        Search(SearchText, true);
    }

    [RelayCommand]
    private void ClearSourceFilter()
    {
        FilteredBySourceUsage = null;
        Search(SearchText, true);
    }

    [RelayCommand]
    private async Task AddUndefinedKey(string? key)
    {
        if (string.IsNullOrEmpty(key)) return;
        await CreateNewItemAsync(key);
        UndefinedKeys.Remove(key);
    }

    /// <summary>Opens the file of a usage in the configured external editor.</summary>
    [RelayCommand]
    private void OpenUsage(KeyUsage? usage)
    {
        if (usage == null) return;
        var roots = ProjectSettings?.SourceRoots is { Count: > 0 } r ? r : [];
        var root = roots.Count > 0 ? Path.GetFullPath(Path.Combine(CurrentPath, roots[0])) : CurrentPath;
        var fullPath = ResolveSourceUsagePath(usage);
        var editor = ProjectSettings?.ExternalEditor ?? "code --goto \"{file}:{line}\"";
        try { System.Diagnostics.Process.Start(PlatformService.EditorStartInfo(editor, fullPath, usage.Line, usage.Column)); }
        catch (Exception ex) when (ex is FormatException or System.ComponentModel.Win32Exception or IOException or ArgumentException)
        { StatusText = _errors.Note(ex, "Could not open the source location"); }
    }

    [RelayCommand]
    private void OpenScanDiagnostic(SourceScanDiagnostic? diagnostic)
    {
        if (diagnostic?.File == null || !SourceScanDiagnostics.Contains(diagnostic)) return;
        OpenUsage(new KeyUsage(diagnostic.Code, diagnostic.File, diagnostic.Line ?? 1, "") { Column = diagnostic.Column ?? 1 });
    }

    internal string ResolveSourceUsagePath(KeyUsage usage)
    {
        var roots = ProjectSettings?.SourceRoots;
        var root = _sourceCodeService is IProjectSourceCodeService || roots is not { Count: > 0 } ? CurrentPath : Path.GetFullPath(Path.Combine(CurrentPath, roots[0]));
        return Path.IsPathRooted(usage.FilePath) ? usage.FilePath : Path.GetFullPath(Path.Combine(root, usage.FilePath));
    }

    [RelayCommand]
    private void OpenInEditor(string? key)
    {
        if (!string.IsNullOrEmpty(key)) OpenUsage(_sourceCodeService.FindUsages(key).FirstOrDefault());
    }

    // ───────────────────────── Inspector ─────────────────────────

    [ObservableProperty] private string selectedKeyNamespace = string.Empty;
    [ObservableProperty] private string selectedKeyComment = string.Empty;
    [ObservableProperty] private string selectedKeyAuditInfo = string.Empty;
    [ObservableProperty] private bool hasSelectedKeyDetails;
    [ObservableProperty] private string? ghostSuggestion;
    private TranslationItemViewModel? _ghostTarget;

    partial void OnGhostSuggestionChanged(string? value)
    {
        if (_ghostTarget != null) _ghostTarget.GhostText = null;
        _ghostTarget = string.IsNullOrEmpty(value) ? null : FocusedTranslationItem;
        if (_ghostTarget != null) _ghostTarget.GhostText = value;
    }

    /// <summary>Accepts the ghost text into an empty field. Returns false when there was nothing to accept.</summary>
    internal bool AcceptGhostText(TranslationItemViewModel item)
    {
        if (IsAuditMode || !item.IsEmpty || string.IsNullOrEmpty(item.GhostText)) return false;
        item.Value = item.GhostText;
        item.GhostText = null;
        return true;
    }

    /// <summary>
    /// Renames a <c>{{ }}</c> placeholder token in every language's value of one key, as a single undo step. Only the
    /// exact token is replaced (e.g. <c>{{name}}</c> → <c>{{username}}</c>); other text is untouched. Scoped to the
    /// named-double syntax so "the same token" is unambiguous. Returns the number of values changed.
    /// </summary>
    internal int RenamePlaceholderAcrossLanguages(string key, string oldToken, string newToken)
    {
        if (IsAuditMode || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(oldToken) || oldToken == newToken) return 0;
        // Only accept well-formed {{ }} tokens, so this can never corrupt a value with arbitrary text.
        if (Toucan.Core.Services.PlaceholderService.NamedDouble(oldToken) is not [var o] || o != oldToken) return 0;
        if (Toucan.Core.Services.PlaceholderService.NamedDouble(newToken) is not [var n] || n != newToken) return 0;

        var items = ItemsForEditorKey(key).Where(t => t.Value.Contains(oldToken, StringComparison.Ordinal)).ToList();
        if (items.Count == 0) return 0;

        FlushPendingEdits();
        var changed = RecordBulkEdit(items, () =>
        {
            foreach (var item in items)
                item.Value = item.Value.Replace(oldToken, newToken, StringComparison.Ordinal);
        });

        if (changed.Count > 0)
        {
            NotifyBulkValueChanges([.. changed]);
            foreach (var vm in PagingController.Data.SelectMany(g => g.AllItems)) vm.Refresh();
            UpdateSummaryInfo();
            StatusText = $"Renamed {oldToken} to {newToken} in {changed.Count} value(s).";
        }
        return changed.Count;
    }

    /// <summary>
    /// Prompts for a new name for a <c>{{ }}</c> placeholder and renames it across every language of the key, as one
    /// undo step. Used by the editor card's right-click menu, which is portable (no modifier keys). The parameter is
    /// "key\toldToken".
    /// </summary>
    [RelayCommand]
    private async Task RenamePlaceholder(string? keyAndToken)
    {
        if (IsAuditMode || string.IsNullOrEmpty(keyAndToken)) return;
        var parts = keyAndToken.Split('\t', 2);
        if (parts.Length != 2) return;
        var (key, oldToken) = (parts[0], parts[1]);

        var inner = oldToken.Trim('{', '}');
        var newInner = await _dialogService.ShowPromptAsync("Rename placeholder", $"Rename {oldToken} in every language of this key.", inner);
        if (string.IsNullOrWhiteSpace(newInner) || newInner == inner) return;
        var newToken = "{{" + newInner.Trim() + "}}";
        if (RenamePlaceholderAcrossLanguages(key, oldToken, newToken) == 0)
            StatusText = $"Could not rename {oldToken}: the new name must be a plain {{ }} placeholder.";
    }

    /// <summary>
    /// Syncs the placeholder the user just changed in the focused field to every other language of the same key: if the
    /// focused value has a <c>{{ }}</c> token the source does not, and the source has exactly one the focused value does
    /// not, treat it as a rename and apply it across the key. One gesture, one undo step.
    /// </summary>
    [RelayCommand]
    private void SyncPlaceholderToAllLanguages()
    {
        var focused = FocusedTranslationItem;
        if (focused is null || IsAuditMode) { StatusText = "Click into a translation field first."; return; }

        var source = ItemsForEditorKey(focused.Namespace).FirstOrDefault(t => t.Language == PrimaryLanguage);
        if (source is null) return;

        var sourceTokens = Toucan.Core.Services.PlaceholderService.NamedDouble(source.Value);
        var focusedTokens = Toucan.Core.Services.PlaceholderService.NamedDouble(focused.Value);
        var added = focusedTokens.Where(t => !sourceTokens.Contains(t)).ToList();   // in the field, not in source
        var dropped = sourceTokens.Where(t => !focusedTokens.Contains(t)).ToList(); // in source, not in the field

        if (added.Count == 1 && dropped.Count == 1)
        {
            // The user renamed dropped -> added in this field; apply the rename to the source and every language.
            RenamePlaceholderAcrossLanguages(focused.Namespace, dropped[0], added[0]);
        }
        else
        {
            StatusText = "Edit one placeholder in this field first, then sync it to the other languages.";
        }
    }

    public ObservableCollection<KeyLanguageStatus> SelectedKeyLanguages { get; } = [];
    public ObservableCollection<SuggestionItem> Suggestions { get; } = [];
    public ObservableCollection<SuggestionItem> MemoryMatches { get; } = [];
    public ObservableCollection<KeyUsage> SelectedKeyUsages { get; } = [];

    /// <summary>Placeholders parsed from the source value of the selected key, shown so a translator knows what must survive.</summary>
    public ObservableCollection<string> SelectedKeyPlaceholders { get; } = [];

    public bool HasSuggestions => Suggestions.Count > 0;
    public bool HasMemoryMatches => MemoryMatches.Count > 0;
    public bool HasSelectedKeyUsages => SelectedKeyUsages.Count > 0;
    public bool HasSelectedKeyPlaceholders => SelectedKeyPlaceholders.Count > 0;

    /// <summary>Refreshes the inspector for the currently selected key.</summary>
    private void RefreshInspector()
    {
        RefreshGlossary();
        var ns = SelectedGroup?.Namespace ?? SelectedNode?.Namespace;
        SelectedKeyLanguages.Clear();
        Suggestions.Clear();
        SelectedKeyUsages.Clear();
        SelectedKeyPlaceholders.Clear();

        var items = string.IsNullOrEmpty(ns) ? [] : ItemsForEditorKey(ns).ToList();
        HasSelectedKeyDetails = items.Count > 0;
        SelectedKeyNamespace = ns ?? string.Empty;

        if (items.Count > 0)
        {
            SelectedKeyComment = items.FirstOrDefault(t => !string.IsNullOrEmpty(t.Comment))?.Comment ?? string.Empty;
            foreach (var item in items.OrderBy(t => t.Language == PrimaryLanguage ? 0 : 1).ThenBy(t => t.Language, StringComparer.Ordinal))
            {
                var status = string.IsNullOrEmpty(item.Value) ? "empty" : item.IsApproved ? "approved" : item.NeedsReview ? "needs review" : item.ChangeType == ChangeType.Suggestion ? "machine" : "translated";
                SelectedKeyLanguages.Add(new KeyLanguageStatus(item.Language, status, item.Value));
            }

            var audited = items.Where(t => t.LastModifiedUtc.HasValue).OrderByDescending(t => t.LastModifiedUtc).FirstOrDefault();
            SelectedKeyAuditInfo = audited == null
                ? "No change history recorded."
                : $"Last modified {audited.LastModifiedUtc!.Value.ToLocalTime():g} ({audited.ChangeType})"
                  + (audited.ApprovedAtUtc.HasValue ? $"\nApproved {audited.ApprovedAtUtc.Value.ToLocalTime():g}" : string.Empty);
            if (ProjectSettings?.ProjectPath is { Length: > 0 } root && ns is not null)
            {
                var reviews = items.SelectMany(t => ReviewHistory.For(root, ns, t.Language)).OrderBy(e => e.Utc).TakeLast(10).ToList();
                if (reviews.Count > 0)
                    SelectedKeyAuditInfo += "\n\nReview history:\n" + string.Join("\n", reviews.Select(e =>
                        $"{e.Utc.ToLocalTime():g} · {e.Language} · {e.Action} by {e.Actor}" + (e.Comment is null ? string.Empty : $": {e.Comment}")));
            }

            // Keys whose primary value resembles this one — often reusable wording.
            var source = items.FirstOrDefault(t => t.Language == PrimaryLanguage && !string.IsNullOrWhiteSpace(t.Value));
            if (source != null)
            {
                foreach (var p in Toucan.Core.Services.PlaceholderService.Extract(source.Value)
                             .Select(p => p.Text).Distinct(StringComparer.Ordinal))
                    SelectedKeyPlaceholders.Add(p);

                var similar = AllTranslation
                    .Where(t => t.Language == PrimaryLanguage && t.Namespace != ns && !string.IsNullOrWhiteSpace(t.Value))
                    .Select(t => (Item: t, Score: _fuzzySearch.ComputeTrigramSimilarity(source.Value, t.Value)))
                    .Where(x => x.Score > 0.35)
                    .OrderByDescending(x => x.Score)
                    .Take(6);
                foreach (var (item, score) in similar)
                    Suggestions.Add(new SuggestionItem(item.Namespace, item.Value, $"{score:P0} similar"));
            }

            if (_sourceCodeService.HasScanData)
                foreach (var u in _sourceCodeService.FindUsages(ns!).Take(20)) SelectedKeyUsages.Add(u);
        }
        else
        {
            SelectedKeyComment = string.Empty;
            SelectedKeyAuditInfo = string.Empty;
        }

        OnPropertyChanged(nameof(HasSuggestions));
        OnPropertyChanged(nameof(HasSelectedKeyUsages));
        OnPropertyChanged(nameof(HasSelectedKeyPlaceholders));
        RefreshMemoryMatches();
    }

    /// <summary>Looks up TM matches for the selected key's source text in each target language.</summary>
    private void RefreshMemoryMatches()
    {
        MemoryMatches.Clear();
        var ns = SelectedGroup?.Namespace ?? SelectedNode?.Namespace;
        var source = string.IsNullOrEmpty(ns) ? null : ItemsForEditorKey(ns).FirstOrDefault(t => t.Language == PrimaryLanguage && !string.IsNullOrWhiteSpace(t.Value));
        if (source != null)
        {
            var threshold = AppOptions.TmSimilarityThreshold;
            var max = Math.Max(1, AppOptions.TmMaxSuggestions);
            foreach (var lang in OrderedLanguages().Where(l => l != PrimaryLanguage))
            {
                foreach (var m in _translationMemory.Search(source.Value, PrimaryLanguage, lang, threshold, max))
                    MemoryMatches.Add(new SuggestionItem(lang, m.TargetText, $"{m.Similarity:P0} Â· {m.SourceText}"));
            }
        }
        OnPropertyChanged(nameof(HasMemoryMatches));
        OnPropertyChanged(nameof(TmEntryCount));
    }

    internal void UpdateGhostSuggestion(TranslationItemViewModel item)
    {
        GhostSuggestion = null;
        if (_ghostTarget != null) { _ghostTarget.GhostText = null; _ghostTarget = null; }
        if (!AppOptions.TmAutoSuggest || item.Language == PrimaryLanguage) return;
        var id = Workspace.GetProjectionEntryId(item.Model);
        var source = AllTranslation.FirstOrDefault(t => t.Namespace == item.Namespace && t.Language == PrimaryLanguage
            && (!HasDocumentNavigation || Workspace.GetProjectionEntryId(t) == id));
        if (source == null || string.IsNullOrWhiteSpace(source.Value)) return;
        GhostSuggestion = _translationMemory.Search(source.Value, PrimaryLanguage, item.Language, AppOptions.TmSimilarityThreshold, 1).FirstOrDefault()?.TargetText;
    }

    // ───────────────────────── Translation memory ─────────────────────────

    public string TmEntryCount => _translationMemory.Count.ToString("N0", CultureInfo.CurrentCulture);

    /// <summary>Learns (source → target) pairs from keys edited this session.</summary>
    private void FeedTranslationMemory(IEnumerable<string> keys)
    {
        var keySet = keys.ToHashSet(StringComparer.Ordinal);
        if (keySet.Count == 0) return;
        var primary = PrimaryLanguage;
        var sources = AllTranslation.Where(t => t.Language == primary && keySet.Contains(t.Namespace) && !string.IsNullOrWhiteSpace(t.Value))
            .GroupBy(t => t.Namespace).ToDictionary(g => g.Key, g => g.First().Value);
        var entries = AllTranslation
            .Where(t => t.Language != primary && keySet.Contains(t.Namespace) && !string.IsNullOrWhiteSpace(t.Value) && sources.ContainsKey(t.Namespace))
            .Select(t => new TranslationMemoryEntry(sources[t.Namespace], t.Value, primary, t.Language, DateTime.UtcNow))
            .ToList();
        if (entries.Count > 0) _translationMemory.AddRange(entries);
        OnPropertyChanged(nameof(TmEntryCount));
    }

    [RelayCommand]
    private void LearnProjectIntoMemory()
    {
        FeedTranslationMemory(AllTranslation.ToNamespaces());
        StatusText = $"Translation memory now has {TmEntryCount} entries.";
        RefreshMemoryMatches();
    }

    [RelayCommand]
    private async Task ImportTmx()
    {
        var file = await _dialogService.SelectFileAsync(CurrentPath, "Import TMX", [new FileFilter("TMX", "*.tmx"), new FileFilter("All files", "*")]);
        if (file == null) return;
        try
        {
            var entries = TmxService.ImportTmx(file);
            _translationMemory.AddRange(entries.Select(e => new TranslationMemoryEntry(e.SourceText, e.TargetText, e.SourceLang, e.TargetLang, e.CreatedDate ?? DateTime.UtcNow)));
            StatusText = $"Imported {entries.Count} TM entries.";
            RefreshMemoryMatches();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException or FormatException)
        {
            await _errors.ShowAsync(ex, "Translation Memory", "TMX import failed");
        }
    }

    [RelayCommand]
    private async Task ExportTmx()
    {
        if (_translationMemory.Count == 0)
        {
            await _messageService.ShowMessageAsync("Translation memory is empty.", "Translation Memory");
            return;
        }
        var file = await _dialogService.SaveFileAsync(CurrentPath, "translation-memory.tmx", "Export TMX", [new FileFilter("TMX", "*.tmx")]);
        if (file == null) return;
        try
        {
            var entries = _translationMemory.GetAllEntries();
            TmxService.ExportTmx(entries, file);
            StatusText = $"Exported {entries.Count} TM entries.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _errors.ShowAsync(ex, "Translation Memory", "TMX export failed");
        }
    }

    [RelayCommand]
    private async Task ClearTm()
    {
        if (_translationMemory.Count == 0) return;
        if (!await _messageService.ConfirmAsync($"Delete all {TmEntryCount} translation memory entries?", "Translation Memory", "Delete", "Cancel")) return;
        _translationMemory.Clear();
        GhostSuggestion = null;
        RefreshMemoryMatches();
        StatusText = "Translation memory cleared.";
    }
}
