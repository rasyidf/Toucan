using Microsoft.Extensions.Logging;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Models;

namespace Toucan.Core.Services;

/// <summary>
/// Partial class handling external file change detection and merge logic.
/// Subscribes to IFileWatcherService.FilesChanged and coordinates reload/merge/ignore flows.
/// </summary>
public partial class ProjectLifecycleService
{
    private IExternalChangeHandler? _externalChangeHandler = externalChangeHandler;

    /// <summary>
    /// Optional UI-thread marshaling callback. When set, reload/merge operations
    /// dispatch through this to ensure UI-bound collections are updated on the UI thread.
    /// When null (tests, CLI), execution proceeds directly.
    /// </summary>
    private Func<Func<Task>, Task>? _uiDispatcher;

    /// <summary>
    /// Stores the last-saved snapshot of translations for three-way merge (base).
    /// Updated after each successful load or save.
    /// </summary>
    private IReadOnlyList<TranslationItem> _lastSavedSnapshot = [];

    private IUnsavedChangesHandler? _unsavedChangesHandler = unsavedChangesHandler;

    /// <summary>
    /// Sets the unsaved changes handler. Called during service configuration
    /// to allow UI-layer implementations to be wired after construction.
    /// </summary>
    public void SetUnsavedChangesHandler(IUnsavedChangesHandler? handler)
    {
        _unsavedChangesHandler = handler;
    }

    /// <summary>
    /// Sets the external change handler. Called during service configuration
    /// to allow UI-layer implementations to be wired after construction.
    /// </summary>
    public void SetExternalChangeHandler(IExternalChangeHandler? handler)
    {
        _externalChangeHandler = handler;
    }

    /// <summary>
    /// Sets the UI dispatcher callback for marshaling reload/merge operations to the UI thread.
    /// </summary>
    public void SetUiDispatcher(Func<Func<Task>, Task>? dispatcher)
    {
        _uiDispatcher = dispatcher;
    }

    /// <summary>
    /// Subscribes to the file watcher's FilesChanged event.
    /// Called after starting the watcher in OpenProjectAsync.
    /// </summary>
    private void SubscribeToFileWatcher()
    {
        fileWatcher.FilesChanged += OnExternalFilesChanged;
    }

    /// <summary>
    /// Unsubscribes from the file watcher's FilesChanged event.
    /// Called during project cleanup.
    /// </summary>
    private void UnsubscribeFromFileWatcher()
    {
        fileWatcher.FilesChanged -= OnExternalFilesChanged;
    }

    /// <summary>
    /// Updates the last-saved snapshot with a copy of the current translations.
    /// Called after loading or saving the project.
    /// </summary>
    private void UpdateLastSavedSnapshot()
    {
        if (_currentProject != null) _configurationBaseline = ProjectConfiguration.Signature(_currentProject);
        _currentProject?.ExpectedResourceFiles.Clear();
        if (_currentProject != null) _currentProject.IsDirty = false;
        CaptureDiskBaseline();
        _lastSavedSnapshot = translationManagement.Translations
            .Select(t => ResourceEntryOperations.Copy(t))
            .ToList();
        _snapshotIndex = _lastSavedSnapshot
            .GroupBy(t => (t.Language, t.Namespace))
            .ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>
    /// Handles the FilesChanged event from IFileWatcherService.
    /// If not dirty: auto-reload. If dirty: prompt user.
    /// </summary>
    private async void OnExternalFilesChanged(object? sender, EventArgs e)
    {
        if (!IsProjectOpen || _currentProject is null)
            return;

        var settings = _currentProject;
        var session = workspace?.SessionId;
        if (e is FileWatcherChangeEventArgs notification &&
            (!string.Equals(Path.GetFullPath(notification.Root), Path.GetFullPath(settings.ProjectPath), StringComparison.Ordinal) || notification.Generation != fileWatcher.WatchGeneration)) return;
        Task DispatchForSession(Func<Task> action) => DispatchToUiAsync(() =>
            ReferenceEquals(_currentProject, settings) && workspace?.SessionId == session ? action() : Task.CompletedTask);

        try
        {
            if (!translationManagement.IsDirty && workspace?.IsDirty != true)
            {
                // Not dirty: auto-reload affected files, update snapshot
                await DispatchForSession(() => ReloadFromDiskAsync(discardDirty: false)).ConfigureAwait(false);
            }
            else
            {
                // Dirty: prompt user with Reload/Merge/Ignore options
                if (_externalChangeHandler is null)
                {
                    // No handler available — ignore by default (e.g., in tests)
                    logger.LogDebug("External file changes detected but no handler available; ignoring.");
                    return;
                }

                var choice = await _externalChangeHandler.PromptAsync().ConfigureAwait(false);

                switch (choice)
                {
                    case ExternalChangeChoice.Reload:
                        await DispatchForSession(() => ReloadFromDiskAsync(discardDirty: true)).ConfigureAwait(false);
                        break;

                    case ExternalChangeChoice.Merge:
                        await DispatchForSession(MergeExternalChangesAsync).ConfigureAwait(false);
                        break;

                    case ExternalChangeChoice.Ignore:
                        // Do nothing — retain in-memory state
                        logger.LogDebug("User chose to ignore external file changes.");
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error handling external file changes");
        }
    }

    /// <summary>
    /// Dispatches work through the UI thread marshaler if available, otherwise executes directly.
    /// </summary>
    private Task DispatchToUiAsync(Func<Task> work)
    {
        return _uiDispatcher is not null ? _uiDispatcher(work) : work();
    }

    /// <summary>
    /// Reloads all translations from disk, clears dirty state, and updates the snapshot.
    /// Used for both auto-reload (not dirty) and explicit Reload choice.
    /// </summary>
    private async Task ReloadFromDiskAsync(bool discardDirty)
    {
        if (_currentProject is null)
            return;

        var folderPath = _currentProject.ProjectPath;

        try
        {
            // Reload translations from disk
            var loadResult = projectService.LoadProject(folderPath);
            var translations = loadResult.Translations;
            // Files added on disk can repeat keys (another project copied into the folder): keep what is open
            // rather than load a state the workspace cannot hold.
            if (loadResult.Source is null && DuplicateEntries(translations) is { } duplicate)
            {
                logger.LogWarning("Not reloading {FolderPath}: {Problem}", folderPath, duplicate);
                notificationCenter?.Publish("toucan", new() { Title = "External changes not loaded", Message = duplicate, Severity = Toucan.Plugins.NotificationSeverity.Warning, Sticky = true });
                return;
            }
            _currentProject.ResourceDocuments = loadResult.Settings.ResourceDocuments;

            if (loadResult.Source is not null && workspace?.Source is not null)
            {
                var previous = workspace.Source;
                var refresh = workspace.ReloadSource(loadResult.Source, discardDirty);
                AcknowledgeSourceVersions(workspace.Source!, previous);
                if (!discardDirty && refresh.Conflicts.Count > 0)
                {
                    logger.LogWarning("External changes conflict with {Count} dirty documents; local edits and their original versions were retained.", refresh.Conflicts.Count);
                    var conflictPaths = refresh.Conflicts.Select(id => previous.Documents.Single(d => d.Id == id).RelativePath).ToList();
                    notificationCenter?.Publish("toucan", new()
                    {
                        Title = "External Changes Conflict",
                        Message = $"External changes conflict with {refresh.Conflicts.Count} dirty document(s). Local edits and original versions were retained.",
                        Severity = Toucan.Plugins.NotificationSeverity.Warning,
                        Sticky = true
                    });
                    if (_externalChangeHandler is not null)
                        await _externalChangeHandler.ShowDocumentConflictsAsync(conflictPaths).ConfigureAwait(false);
                }
                UpdateLastSavedSnapshot();
                return;
            }

            // Reload comments first: they are part of the baseline the store records
            try
            {
                if (loadResult.Source is null) commentPersistence.LoadComments(folderPath, _currentProject.SaveFormat, translations);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to reload comments after external change");
            }

            // Re-initialize the translation management service (clears dirty and sets new baselines)
            translationManagement.Initialize(translations);

            // Update the file watcher snapshot
            workspace?.ReloadProjection(saved: true);
            fileWatcher.TakeSnapshot();

            // Update the last-saved snapshot
            UpdateLastSavedSnapshot();

            if (logger.IsEnabled(LogLevel.Information))
                logger.LogInformation("Project reloaded from disk after external changes: {FolderPath}", folderPath);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to reload project from disk: {FolderPath}", folderPath);
        }
    }

    /// <summary>
    /// Performs a three-way merge between base (last save), mine (in-memory), and theirs (disk).
    /// Applies non-conflicting changes automatically, then presents conflicts to the user.
    /// </summary>
    private async Task MergeExternalChangesAsync()
    {
        if (_currentProject is null)
            return;

        var folderPath = _currentProject.ProjectPath;

        try
        {
            // Load "theirs" from disk
            var loadResult = projectService.LoadProject(folderPath);
            var theirs = loadResult.Translations;
            if (loadResult.Source is null && DuplicateEntries(theirs) is { } duplicate)
            {
                logger.LogWarning("Not merging {FolderPath}: {Problem}", folderPath, duplicate);
                notificationCenter?.Publish("toucan", new() { Title = "External changes not loaded", Message = duplicate, Severity = Toucan.Plugins.NotificationSeverity.Warning, Sticky = true });
                return;
            }
            if (loadResult.Source is not null && workspace?.Source is not null)
            {
                var previous = workspace.Source;
                var refresh = workspace.ReloadSource(loadResult.Source);
                AcknowledgeSourceVersions(workspace.Source!, previous);
                if (refresh.Conflicts.Count > 0)
                {
                    logger.LogWarning("External changes conflict with {Count} dirty documents; local edits and their original versions were retained.", refresh.Conflicts.Count);
                    var conflictPaths = refresh.Conflicts.Select(id => previous.Documents.Single(d => d.Id == id).RelativePath).ToList();
                    notificationCenter?.Publish("toucan", new()
                    {
                        Title = "External Changes Conflict",
                        Message = $"External changes conflict with {refresh.Conflicts.Count} dirty document(s). Local edits and original versions were retained.",
                        Severity = Toucan.Plugins.NotificationSeverity.Warning,
                        Sticky = true
                    });
                    if (_externalChangeHandler is not null)
                        await _externalChangeHandler.ShowDocumentConflictsAsync(conflictPaths).ConfigureAwait(false);
                }
                UpdateLastSavedSnapshot();
                return;
            }

            // "base" is the last-saved snapshot
            var baseSnapshot = _lastSavedSnapshot;

            // "mine" is the current in-memory state
            var mine = translationManagement.Translations.ToList();

            // Compute three-way diff
            var diffResult = diffMerge.ComputeDiff(baseSnapshot, mine, theirs);

            // Apply non-conflicting changes automatically
            var mergeResult = diffMerge.ApplyNonConflicting(diffResult, translationManagement);

            if (mergeResult.Conflicts.Count > 0 && _externalChangeHandler is not null)
            {
                // Present conflicts to the user for resolution
                var resolved = await _externalChangeHandler
                    .ShowConflictResolutionAsync(mergeResult.Conflicts)
                    .ConfigureAwait(false);

                if (resolved is not null)
                {
                    // Apply resolved values to in-memory state
                    ApplyResolvedConflicts(resolved);
                }
                else
                {
                    // User cancelled conflict resolution — non-conflicting changes already applied
                    if (logger.IsEnabled(LogLevel.Information))
                        logger.LogInformation("User cancelled conflict resolution; non-conflicting changes were already applied.");
                }
            }

            // Update the file watcher snapshot (we've acknowledged disk changes)
            workspace?.ReloadProjection(saved: false);
            fileWatcher.TakeSnapshot();

            // Update the last-saved snapshot to reflect the new disk state
            UpdateLastSavedSnapshot();

            if (logger.IsEnabled(LogLevel.Information))
                logger.LogInformation(
                    "Merge completed: {AutoApplied} auto-applied, {Conflicts} conflicts",
                    mergeResult.AutoApplied,
                    mergeResult.Conflicts.Count);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to merge external changes: {FolderPath}", folderPath);
        }
    }

    private void AcknowledgeSourceVersions(WorkspaceSource source, WorkspaceSource previous)
    {
        var versions = source.Documents.Select(d => new FileVersionChange(d.RelativePath, null, d.Version))
            .Concat(source.Artifacts.Select(a => new FileVersionChange(a.RelativePath, null, a.Version))).ToArray();
        var known = versions.Select(v => v.RelativePath).ToHashSet(StringComparer.Ordinal);
        var removed = previous.Documents.Select(d => d.RelativePath).Concat(previous.Artifacts.Select(a => a.RelativePath))
            .Where(path => !known.Contains(path)).Select(path => new FileVersionChange(path, null, null));
        fileWatcher.AcknowledgeWrites(source.Root, versions.Concat(removed).ToArray());
    }

    /// <summary>
    /// Applies user-resolved conflict entries to the in-memory translation collection.
    /// Each resolved entry updates or adds the item with the user's chosen value.
    /// </summary>
    private void ApplyResolvedConflicts(IReadOnlyList<DiffEntry> resolvedEntries)
    {
        foreach (var entry in resolvedEntries)
        {
            // Find the matching in-memory item by composite key
            var item = translationManagement.Translations
                .FirstOrDefault(t => t.Language == entry.Language && t.Namespace == entry.Namespace);

            if (item is not null && entry.TheirsValue is not null)
            {
                // The resolved value is stored in TheirsValue for "accept theirs" or MineValue for "keep mine"
                // The conflict resolution dialog returns the chosen value in TheirsValue
                translationManagement.NotifyValueChanged(item, entry.TheirsValue);
            }
            else if (item is null && entry.TheirsValue is not null)
            {
                // Item was added on disk and resolved — add it
                translationManagement.AddItems([entry.TheirsItem is { } source ? ResourceEntryOperations.Copy(source) : new TranslationItem
                {
                    Language = entry.Language,
                    Namespace = entry.Namespace,
                    Value = entry.TheirsValue
                }]);
            }
        }
    }
}
