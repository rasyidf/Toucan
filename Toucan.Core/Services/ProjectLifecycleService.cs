using Toucan.Core.Services.Validation;
using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Toucan.Core.Contracts;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Models;

namespace Toucan.Core.Services;

/// <summary>
/// Orchestrates Open, Close, Save, and Save As flows for translation projects.
/// All project-opening paths funnel through this service for consistent behavior.
/// </summary>
public partial class ProjectLifecycleService(
    IProjectService projectService,
    ITranslationManagementService translationManagement,
    IFileWatcherService fileWatcher,
    IValidationPipeline validationPipeline,
    IAutoSaveService autoSave,
    IDiffMergeEngine diffMerge,
    IAuditService auditService,
    IRecentProjectService recentProjects,
    ICommentPersistenceService commentPersistence,
    LanguageManagementService languageManagement,
    IUnsavedChangesHandler? unsavedChangesHandler,
    IExternalChangeHandler? externalChangeHandler,
    ILogger<ProjectLifecycleService> logger,
    IRecoveryDraftService? recoveryDrafts = null,
    Plugins.IPluginActivationService? pluginActivation = null,
    WorkspaceService? workspace = null, WorkspaceDocumentSaveCoordinator? documentSaves = null, WorkspaceExportPlanner? exportPlanner = null, WorkspaceDocumentSaveExecutor? documentExecutor = null,
    Plugins.INotificationCenter? notificationCenter = null, IProjectDefaultsService? projectDefaults = null,
    Sources.ISourceConnectionService? sources = null,
    Sources.SyncCoordinator? sync = null) : IProjectLifecycleService, IDisposable, IAsyncDisposable
{
    // Without a full connection service (no accounts or adapters), plugin-owned connections still open and close with the project.
    private readonly Sources.ISourceConnectionService? _sources = sources ?? (pluginActivation is null ? null : new Sources.SourceConnectionService(pluginActivation));
    private bool _sourcesSubscribed;

    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private ProjectSettings? _currentProject;

    /// <inheritdoc />
    public bool IsProjectOpen => _currentProject != null;

    /// <inheritdoc />
    public ProjectSettings? CurrentProject => _currentProject;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> ConnectionStates =>
        _sources?.WorkspaceId is null ? new Dictionary<string, string>() : _sources.Connections.ToDictionary(c => c.ConnectionId, c => c.Summary, StringComparer.Ordinal);

    /// <inheritdoc />
    public event EventHandler<ConnectionStateChangedEventArgs>? ConnectionStateChanged;

    /// <inheritdoc />
    public Sources.ISourceConnectionService? Sources => _sources;

    private void SetConnectionState(string connectionId, string state) =>
        ConnectionStateChanged?.Invoke(this, new ConnectionStateChangedEventArgs(connectionId, state));

    private void SubscribeToSources()
    {
        if (_sources is null || _sourcesSubscribed) return;
        _sourcesSubscribed = true;
        _sources.StatusChanged += (_, e) => SetConnectionState(e.Status.ConnectionId, e.Status.Summary);
    }

    private async Task OpenSourcesAsync(string folderPath, CancellationToken ct)
    {
        if (_sources is null || _currentProject is null) return;
        SubscribeToSources();
        await _sources.OpenWorkspaceAsync(folderPath, _currentProject.Sources, ct).ConfigureAwait(false);
        sync?.Open(folderPath, _currentProject.Sources);
    }

    private async Task CloseSourcesAsync()
    {
        sync?.Close();
        if (_sources is not null) await _sources.CloseWorkspaceAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public event EventHandler<ProjectChangedEventArgs>? ProjectChanged;

    /// <inheritdoc />
    public async Task<ProjectOpenResult> OpenProjectAsync(string folderPath, IProgress<ScanProgress>? progress = null, CancellationToken ct = default)
    {
        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await OpenProjectCoreAsync(folderPath, null, progress, ct).ConfigureAwait(false);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task<ProjectOpenResult> OpenMigrationAsync(string path, MigrationReport report, IProgress<ScanProgress>? progress = null, CancellationToken ct = default)
    {
        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await OpenProjectCoreAsync(path, report, progress, ct).ConfigureAwait(false);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// Says why loaded translations cannot form one project: the same key twice for a language, which happens when a
    /// folder holds several projects (for example a folder of repositories). Null when every key and language is unique.
    /// </summary>
    internal static string? DuplicateEntries(IEnumerable<TranslationItem> translations)
    {
        var seen = new Dictionary<(string Key, string Language), TranslationItem>();
        foreach (var item in translations)
        {
            if (seen.TryAdd((item.Namespace, item.Language), item)) continue;
            var first = seen[(item.Namespace, item.Language)];
            var where = first.Identity is { ResourceId.Length: > 0 } a && item.Identity is { ResourceId.Length: > 0 } b && a.ResourceId != b.ResourceId
                ? $" in {a.ResourceId} and {b.ResourceId}" : string.Empty;
            return $"This folder has the key \"{item.Namespace}\" ({item.Language}) more than once{where}. "
                + "It may hold several projects: open each project's own folder.";
        }
        return null;
    }

    private async Task<ProjectOpenResult> OpenProjectCoreAsync(string folderPath, MigrationReport? migration, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var requestedPath = folderPath;
        if (File.Exists(folderPath)) folderPath = Path.GetDirectoryName(Path.GetFullPath(folderPath))!;
        // Validate the target folder before changing the workspace.
        if (!Directory.Exists(folderPath))
        {
            logger.LogWarning("Project folder not found: {FolderPath}", folderPath);
            recentProjects.Remove(folderPath);
            recentProjects.Save();
            return new ProjectOpenResult(ProjectOpenStatus.FolderNotFound, $"Folder not found: {folderPath}");
        }

        if (migration != null && IsProjectOpen && translationManagement.IsDirty &&
            Path.GetFullPath(_currentProject!.ProjectPath).Equals(Path.GetFullPath(folderPath), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            return new ProjectOpenResult(ProjectOpenStatus.ManifestInvalid, "Save the active project's edits before migrating another project in the same folder.");

        async Task<(ProjectLoadResult? Loaded, ProjectOpenResult? Failure)> StageAsync()
        {
            try
            {
                // Off the UI thread: a large folder can take a long time and must stay cancellable.
                // No ConfigureAwait(false): the steps below and ProjectChanged handlers expect the caller's (UI) context.
                var loaded = await Task.Run(() => projectService.LoadProject(requestedPath, progress, ct), ct);
                if (loaded.Source is null && DuplicateEntries(loaded.Translations) is { } duplicate)
                {
                    logger.LogWarning("Not opening {FolderPath}: {Problem}", folderPath, duplicate);
                    return (null, new ProjectOpenResult(ProjectOpenStatus.ManifestInvalid, duplicate));
                }
                if (migration != null && !migration.InputsUnchanged(folderPath)) throw new IOException("Migration inputs changed after preview. Review a new preview.");
                if (migration != null) loaded.Settings.LastMigrationReport = migration;
                return (loaded, null);
            }
            catch (OperationCanceledException)
            {
                if (logger.IsEnabled(LogLevel.Information))
                    logger.LogInformation("Project open cancelled while scanning: {FolderPath}", folderPath);
                return (null, new ProjectOpenResult(ProjectOpenStatus.Cancelled));
            }
            catch (FormatUnavailableException ex)
            {
                logger.LogWarning(ex, "Project format unavailable in: {FolderPath}", folderPath);
                return (null, new ProjectOpenResult(ProjectOpenStatus.FormatUnavailable, ex.Message));
            }
            catch (Exception ex) when (ex is JsonException or System.Xml.XmlException or ArgumentException or FormatException or InvalidOperationException or IOException)
            {
                logger.LogError(ex, "Failed to parse project manifest in: {FolderPath}", folderPath);
                return (null, new ProjectOpenResult(ProjectOpenStatus.ManifestInvalid, $"Invalid project manifest: {ex.Message}"));
            }
        }
        var (loadResult, failure) = await StageAsync();
        if (failure is not null) return failure;
        var reloadAfterClose = IsProjectOpen && (translationManagement.IsDirty || workspace?.IsDirty == true) &&
            string.Equals(Path.GetFullPath(_currentProject!.ProjectPath), Path.GetFullPath(folderPath),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

        // Only replace the active workspace after parsing and validating the entire target.
        // Close the current project after successful target validation.
        if (IsProjectOpen && (translationManagement.IsDirty || workspace?.IsDirty == true))
        {
            var closeResult = await CloseProjectCoreAsync(ct).ConfigureAwait(false);
            if (closeResult == CloseResult.Cancelled)
                return new ProjectOpenResult(ProjectOpenStatus.Cancelled);
        }
        else if (IsProjectOpen)
        {
            // Project is open but not dirty — just clean up
            await CleanupCurrentProjectAsync().ConfigureAwait(false);
        }

        if (reloadAfterClose)
        {
            (loadResult, failure) = await StageAsync();
            if (failure is not null) return failure;
        }
        var settings = loadResult!.Settings;
        var translations = loadResult.Translations;

        // 4. Comments from the sidecar belong to what is on disk, so they are read before the store records its baseline;
        // read after, every saved comment would count as an unsaved edit (MIG-02).
        try
        {
            if (loadResult.Source is null) commentPersistence.LoadComments(folderPath, settings.SaveFormat, translations);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to load comments for: {FolderPath}", folderPath);
        }

        // 5. Initialize ITranslationManagementService with loaded translations
        translationManagement.Initialize(translations);
        // 0.23 copies merged in memory are not in the original files yet: the project has something to save, and the open
        // warning says the next save sets the copies aside.
        if (settings.MergedLegacyCopies.Count > 0) translationManagement.NotifyConfigurationChanged(true);

        // 6. Start IFileWatcherService on the folder
        fileWatcher.Watch(folderPath);
        SubscribeToFileWatcher();

        // 7. Add to recent projects
        recentProjects.Add(folderPath);
        recentProjects.Save();

        // 8. Load audit metadata
        try
        {
            auditService.LoadFromSidecar(folderPath);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to load audit metadata from sidecar for: {FolderPath}", folderPath);
        }

        // 9. Set current project and configure language management
        _currentProject = settings;
        languageManagement.SetProjectSettings(settings);
        // Publish Core state before workspace activators can read or edit through plugin services.
        try
        {
            workspace?.Open(settings, loadResult.Source);
        }
        catch (InvalidOperationException ex)
        {
            // Never leave a half-open project behind: the watcher, the store and the current project would outlive the
            // failed workspace, and every later save, reload or close would fail the same way.
            logger.LogError(ex, "Failed to open the workspace for: {FolderPath}", folderPath);
            await CleanupCurrentProjectAsync().ConfigureAwait(false);
            return new ProjectOpenResult(ProjectOpenStatus.ManifestInvalid, ex.Message);
        }

        // 10. Update last-saved snapshot for three-way merge baseline
        UpdateLastSavedSnapshot();

        // 11. Start auto-save if enabled in effective settings
        if (settings.AutoSaveEnabled == true)
        {
            var interval = TimeSpan.FromSeconds(Math.Clamp(settings.AutoSaveIntervalSeconds ?? 60, 10, 600));
            autoSave.Start(interval);
        }

        // 11b. Leftovers from an earlier session: an unsaved-edits draft, or a save that never finished
        DetectLeftovers(folderPath);
        StartDraftTimer();

        // 11c. Registered plugins activate for this project; failures are reported, never fatal
        try
        {
            if (pluginActivation is not null)
            {
                var activations = await pluginActivation.OpenWorkspaceAsync(folderPath, ct).ConfigureAwait(false);
                foreach (var failed in activations.Where(a => a.Status == Plugins.ActivationStatus.Failed))
                    logger.LogWarning("Plugin {Plugin} could not activate for {FolderPath}: {Error}", failed.PluginId, folderPath, failed.Error);
            }

            // 11d. Content-source connections, after workspace publication: plugin-owned ones open now, adapter ones on first use.
            await OpenSourcesAsync(folderPath, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException)
        {
            await CleanupCurrentProjectAsync().ConfigureAwait(false);
            return new ProjectOpenResult(ProjectOpenStatus.Cancelled);
        }
        catch
        {
            await CleanupCurrentProjectAsync().ConfigureAwait(false);
            throw;
        }

        // 12. Raise ProjectChanged event with Opened
        ProjectChanged?.Invoke(this, new ProjectChangedEventArgs
        {
            ProjectPath = folderPath,
            ChangeType = ProjectChangeType.Opened
        });

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Project opened successfully: {FolderPath}", folderPath);
        return new ProjectOpenResult(ProjectOpenStatus.Success, Warnings: loadResult.Warnings,
            RecoveryDraft: _pendingRecovery, InterruptedSave: HasInterruptedSave);
    }

    /// <inheritdoc />
    public async Task<ProjectOpenResult> CreateAndOpenProjectAsync(string folder, IReadOnlyList<string> languages, string formatId, string? name = null, CancellationToken ct = default)
    {
        // Close the current project after successful target validation.
        if (IsProjectOpen && translationManagement.IsDirty)
        {
            var closeResult = await CloseProjectAsync(ct).ConfigureAwait(false);
            if (closeResult == CloseResult.Cancelled)
                return new ProjectOpenResult(ProjectOpenStatus.Cancelled);
        }
        else if (IsProjectOpen)
        {
            await CleanupCurrentProjectAsync().ConfigureAwait(false);
        }

        // 2. Create the project folder, manifest, and language files
        projectService.CreateProject(folder, languages, formatId, createManifest: true, name);

        // 3. Open through the unified load pipeline
        return await OpenProjectAsync(folder, ct: ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<ProjectSaveResult> SaveProjectAsync(CancellationToken ct = default) => SaveProjectAsync(new SaveOptions(), ct);

    /// <inheritdoc />
    public Task<ProjectSaveResult> SaveProjectAsync(SaveOptions options, CancellationToken ct = default)
    {
        if (!IsProjectOpen || _currentProject is null)
            return Task.FromResult(new ProjectSaveResult(ProjectSaveStatus.FileSystemError, ErrorMessage: "No project is currently open."));

        if (workspace?.Source is not null) return SaveDocumentProjectAsync(options, ct);

        SaveTransaction? transaction = null;
        using var persistence = workspace?.ProtectPersistence();
        IReadOnlyCollection<TranslationItem>? planning = null;
        var planned = -1;
        try
        {
            if (workspace is not null && !workspace.AcceptsEdits)
                return Task.FromResult(new ProjectSaveResult(ProjectSaveStatus.FileSystemError, ErrorMessage: "The workspace is closing."));
            workspace?.CommitProjection(translationManagement.Translations);
            var saveItems = workspace?.SaveProjection() ?? translationManagement.Translations.ToList();
            // 1. Validate. Findings never stop a draft from being saved; only strict policy (approval, delivery) does.
            var findings = !EffectiveSettingsResolver.ResolveBool(_currentProject.ValidateOnSave, projectDefaults?.Load().ValidateOnSave ?? true) && !options.EnforceValidation
                ? []
                : validationPipeline.RunAll(new ProjectValidationContext
                {
                    Project = _currentProject,
                    Items = saveItems,
                    PrimaryLanguage = _currentProject.PrimaryLanguage
                }).ToList();

            var errors = findings.Where(r => r.Severity == ValidationSeverity.Error).ToList();
            if (options.EnforceValidation && errors.Count > 0)
                return Task.FromResult(new ProjectSaveResult(ProjectSaveStatus.ValidationErrors, Errors: errors, Findings: findings));

            // 2. New keys get their files (a namespace missing in a language gets one), so the journal below covers them.
            planning = saveItems;
            try { planned = ProjectService.PlanNewEntries(_currentProject, planning); }
            catch (InvalidOperationException ex)
            {
                // No file fits a new key: nothing was written, and the edits stay open.
                logger.LogWarning("Save refused for {ProjectPath}: {Problem}", _currentProject.ProjectPath, ex.Message);
                return Task.FromResult(new ProjectSaveResult(ProjectSaveStatus.FileSystemError, ErrorMessage: $"{ex.Message} Nothing was saved."));
            }

            // 3. Refuse to overwrite edits made outside Toucan unless the caller said so
            var resources = ProjectService.ResolveResourceDestinations(_currentProject);
            var files = TrackedFiles(_currentProject, resources.Select(r => r.Path));
            if (!options.OverwriteExternalChanges)
            {
                var changed = ExternallyChangedFiles(_currentProject, files);
                if (changed.Count > 0)
                {
                    ProjectService.Unplan(_currentProject, planning, planned);
                    return Task.FromResult(new ProjectSaveResult(ProjectSaveStatus.ExternalChanges,
                        ErrorMessage: $"{changed.Count} project file(s) changed outside Toucan: {string.Join(", ", changed.Select(Path.GetFileName))}. Nothing was saved.",
                        Findings: findings, ExternalFiles: changed));
                }
            }

            // 4. Keep the latest edits in a draft, then snapshot every file the save may touch
            FlushRecoveryDraft();
            var projectPath = _currentProject.ProjectPath;
            transaction = SaveTransaction.Begin(projectPath, files.Append(Path.Combine(projectPath, "toucan.tproj")));

            // 5. Persist translations, comments, audit data and the manifest as one unit
            projectService.SavePlannedResources(_currentProject, saveItems, resources);
            commentPersistence.SaveComments(projectPath, _currentProject.SaveFormat, saveItems);
            auditService.SaveToSidecar(projectPath);
            UpdateManifestTranslationPackages(_currentProject);
            _currentProject.Save();
            transaction.Commit();
            // MIG-01: the merged 0.23 copies are replaced by the files just written.
            if (_currentProject.MergedLegacyCopies.Count > 0)
            {
                LegacyCopyMerge.MoveCopiesToBackup(projectPath, _currentProject.MergedLegacyCopies, DateTimeOffset.Now);
                _currentProject.MergedLegacyCopies.Clear();
            }

            // 6. Everything is on disk: only now do the unsaved edits count as saved
            if (workspace is null) translationManagement.MarkAllSaved();
            else
            {
                translationManagement.MarkSaved(workspace.SaveProjection());
                translationManagement.NotifyConfigurationChanged(false);
            }
            workspace?.MarkSaved();
            DeleteRecoveryDraft();
            fileWatcher.TakeSnapshot();
            UpdateLastSavedSnapshot();
            if (autoSave.IsEnabled)
                autoSave.ResetTimer();

            ProjectChanged?.Invoke(this, new ProjectChangedEventArgs
            {
                ProjectPath = projectPath,
                ChangeType = ProjectChangeType.Saved
            });

            if (logger.IsEnabled(LogLevel.Information))
                logger.LogInformation("Project saved successfully: {ProjectPath}", projectPath);

            return Task.FromResult(new ProjectSaveResult(ProjectSaveStatus.Success, Findings: findings));
        }
        catch (Exception ex)
        {
            if (planning is not null && planned >= 0) ProjectService.Unplan(_currentProject, planning, planned);
            if (ex is not (IOException or UnauthorizedAccessException))
            {
                transaction?.Rollback();
                throw;
            }

            logger.LogError(ex, "Save failed due to file system error");
            var rollback = transaction?.Rollback();
            var detail = rollback switch
            {
                null => "No files were changed.",
                { Complete: true } => "Your files were restored to their previous content.",
                _ => $"{rollback.Failed.Count} file(s) could not be restored ({string.Join(", ", rollback.Failed.Select(f => Path.GetFileName(f.File)))}); Toucan will offer to restore them the next time the project opens."
            };
            // The in-memory edits stay dirty: nothing was reported as saved.
            return Task.FromResult(new ProjectSaveResult(ProjectSaveStatus.FileSystemError, ErrorMessage: $"{ex.Message} {detail} Your unsaved changes are still open."));
        }
    }

    /// <inheritdoc />
    public async Task<ProjectSaveResult> SaveProjectAsAsync(string targetFolder, CancellationToken ct = default)
    {
        if (!IsProjectOpen || _currentProject is null)
            return new ProjectSaveResult(ProjectSaveStatus.FileSystemError, ErrorMessage: "No project is currently open.");

        if (workspace?.Source is not null) return await SaveDocumentProjectAsAsync(targetFolder, ct).ConfigureAwait(false);

        using var persistence = workspace?.ProtectPersistence();
        try
        {
            ct.ThrowIfCancellationRequested();
            workspace?.CommitProjection(translationManagement.Translations);
            var saveItems = workspace?.SaveProjection() ?? translationManagement.Translations;
            var oldPath = _currentProject.ProjectPath;
            var wasAutoSaveEnabled = autoSave.IsEnabled;
            // 1. Create target folder if needed
            Directory.CreateDirectory(targetFolder);

            // 2. Persist translations to new folder
            var newSettings = new ProjectSettings
            {
                Name = _currentProject.Name,
                Description = _currentProject.Description,
                Version = _currentProject.Version,
                PrimaryLanguage = _currentProject.PrimaryLanguage,
                Languages = [.. _currentProject.Languages],
                SaveFormat = _currentProject.SaveFormat,
                TextEncoding = _currentProject.TextEncoding,
                InputEncoding = _currentProject.InputEncoding,
                ResourceSchemaVersion = _currentProject.ResourceSchemaVersion,
                ResourceOptions = _currentProject.ResourceOptions,
                ResourceDocuments = _currentProject.ResourceDocuments.Select(d => new ResourceDocumentState
                {
                    Resource = d.Resource with { },
                    DetectedOptions = d.DetectedOptions,
                    Data = new(d.Data),
                    ExtensionData = d.ExtensionData is null ? null : new(d.ExtensionData)
                }).ToList(),
                Compatibility = _currentProject.Compatibility.ToDictionary(p => p.Key, p => new CompatibilityEnvelope
                {
                    Version = p.Value.Version,
                    Source = p.Value.Source,
                    Data = new(p.Value.Data),
                    ExtensionData = p.Value.ExtensionData is null ? null : new(p.Value.ExtensionData)
                }),
                ExtensionData = _currentProject.ExtensionData is null ? null : new(_currentProject.ExtensionData),
                BabelImport = _currentProject.BabelImport is { } imported ? new BabelImportData
                {
                    SourceFile = imported.SourceFile,
                    JsonLayout = imported.JsonLayout,
                    Configuration = new(imported.Configuration),
                    Concepts = [.. imported.Concepts]
                } : null,
                LineEnding = _currentProject.LineEnding,
                DefaultPathResolver = _currentProject.DefaultPathResolver,
                Spelling = ProjectConfiguration.Copy(_currentProject).Spelling,
                LastMigrationReport = _currentProject.LastMigrationReport,
                Framework = _currentProject.Framework,
                FrameworkOptions = _currentProject.FrameworkOptions with { },
                ScanIncludes = _currentProject.ScanIncludes is null ? null : [.. _currentProject.ScanIncludes],
                ScanExtensions = _currentProject.ScanExtensions is null ? null : [.. _currentProject.ScanExtensions],
                ExcludedDirectories = _currentProject.ExcludedDirectories is null ? null : [.. _currentProject.ExcludedDirectories],
                AutoScanOnOpen = _currentProject.AutoScanOnOpen,
                TranslationPackages = [.. _currentProject.TranslationPackages],
                Sources = [.. _currentProject.Sources.Select(c => c.Clone())],
                SaveEmptyTranslations = _currentProject.SaveEmptyTranslations,
                TranslationOrder = _currentProject.TranslationOrder,
                CopyTemplates = _currentProject.CopyTemplates != null ? [.. _currentProject.CopyTemplates] : null,
                DefaultProvider = _currentProject.DefaultProvider,
                LanguageAliases = _currentProject.LanguageAliases != null
                    ? new Dictionary<string, string>(_currentProject.LanguageAliases)
                    : null,
                LanguageFilePaths = _currentProject.LanguageFilePaths != null
                    ? new Dictionary<string, string>(_currentProject.LanguageFilePaths)
                    : null,
                SourceRoots = _currentProject.SourceRoots != null ? [.. _currentProject.SourceRoots] : null,
                ExternalEditor = _currentProject.ExternalEditor,
                AutoSaveEnabled = _currentProject.AutoSaveEnabled,
                AutoSaveIntervalSeconds = _currentProject.AutoSaveIntervalSeconds,
                RequireValidForApproval = _currentProject.RequireValidForApproval,
                ValidationRules = _currentProject.ValidationRules is null ? null : new(_currentProject.ValidationRules),
                ValidateOnSave = _currentProject.ValidateOnSave,
                Glossary = _currentProject.Glossary.Select(e => new GlossaryEntry { Term = e.Term, Description = e.Description, Forbidden = e.Forbidden, Translations = new(e.Translations) }).ToList(),
                AnalysisConfidenceThreshold = _currentProject.AnalysisConfidenceThreshold,
                Context = _currentProject.Context,
                Formality = _currentProject.Formality,
                PreservePlaceholders = _currentProject.PreservePlaceholders,
                PreviewBeforeApply = _currentProject.PreviewBeforeApply,
                ProjectPath = targetFolder
            };

            // Generated resources are copied byte-for-byte by Save As; they are never serialized as edited values.
            var generated = newSettings.ResourceDocuments.Where(d => d.Resource.Ownership == ResourceOwnership.GeneratedSource)
                .Select(d => (Source: ResourceFilePath.Resolve(_currentProject.ProjectPath, d.Resource.RelativePath),
                    Target: ResourceFilePath.Resolve(targetFolder, d.Resource.RelativePath))).ToList();
            foreach (var (source, target) in generated)
                if (File.Exists(target) && !File.ReadAllBytes(source).AsSpan().SequenceEqual(File.ReadAllBytes(target)))
                    return new ProjectSaveResult(ProjectSaveStatus.FileSystemError, ErrorMessage: "The Save As folder contains a different generated catalog. Choose an empty destination.");
            foreach (var (source, target) in generated)
                if (!File.Exists(target)) { Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(source, target); }
            projectService.Save(newSettings, [], saveItems);

            // 3. Save comments and audit sidecar to new folder
            commentPersistence.SaveComments(targetFolder, newSettings.SaveFormat, saveItems);
            auditService.SaveToSidecar(targetFolder);

            // 4. Update manifest translationPackages and save to new folder
            UpdateManifestTranslationPackages(newSettings);
            newSettings.Save();

            ct.ThrowIfCancellationRequested();
            workspace?.BeginClosing();
            autoSave.Stop();
            StopDraftTimer();
            // Do not hold a thread-affine mutation lease across asynchronous plugin disposal.
            persistence?.Dispose();
            await CloseSourcesAsync().ConfigureAwait(false);
            if (pluginActivation is not null) await pluginActivation.CloseWorkspaceAsync(oldPath).ConfigureAwait(false);
            workspace?.Close();

            // 5. Stop old watcher, start new watcher on new folder
            UnsubscribeFromFileWatcher();
            fileWatcher.Stop();
            fileWatcher.Watch(targetFolder);
            SubscribeToFileWatcher();

            // 6. Update project path in current settings
            _currentProject = newSettings;
            languageManagement.SetProjectSettings(newSettings);

            // 7. Update recent projects
            recentProjects.Add(targetFolder);
            recentProjects.Save();

            // 8. Mark all translations as saved
            translationManagement.MarkAllSaved();
            workspace?.Open(newSettings);
            if (pluginActivation is not null)
                await pluginActivation.OpenWorkspaceAsync(targetFolder, CancellationToken.None).ConfigureAwait(false);
            await OpenSourcesAsync(targetFolder, CancellationToken.None).ConfigureAwait(false);
            StartDraftTimer();

            // 9. Update last-saved snapshot for merge baseline
            UpdateLastSavedSnapshot();

            // 10. Reset auto-save timer if enabled
            if (wasAutoSaveEnabled)
                autoSave.Start(TimeSpan.FromSeconds(Math.Clamp(newSettings.AutoSaveIntervalSeconds ?? 60, 10, 600)));

            // 11. Raise ProjectChanged with Saved
            ProjectChanged?.Invoke(this, new ProjectChangedEventArgs
            {
                ProjectPath = targetFolder,
                ChangeType = ProjectChangeType.Saved
            });

            if (logger.IsEnabled(LogLevel.Information))
                logger.LogInformation("Project saved as to new folder: {TargetFolder}", targetFolder);

            return new ProjectSaveResult(ProjectSaveStatus.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "Save As failed due to file system error: {TargetFolder}", targetFolder);
            return new ProjectSaveResult(ProjectSaveStatus.FileSystemError, ErrorMessage: ex.Message);
        }
    }

    /// <summary>
    /// Updates the translationPackages entries in the manifest so each package's translationUrls
    /// contains one entry per language with its relative file path.
    /// </summary>
    private void UpdateManifestTranslationPackages(ProjectSettings settings)
    {
        // Imported file mappings are authoritative; rebuilding them destroys custom paths and packages.
        if (settings.ResourceDocuments.Count > 0)
        {
            settings.TranslationPackages = settings.ResourceDocuments.GroupBy(d => d.Resource.Package).Select(g => new TranslationPackage
            {
                Name = g.Key,
                TranslationUrls = g.Select(d => new TranslationUrl { Language = d.Resource.Language, Path = d.Resource.RelativePath }).ToList()
            }).ToList();
            return;
        }
        // Ensure at least one package exists
        if (settings.TranslationPackages.Count == 0)
            settings.TranslationPackages.Add(new TranslationPackage { Name = "main" });

        var package = settings.TranslationPackages[0];
        package.TranslationUrls = settings.Languages
            .Select(lang => new TranslationUrl
            {
                Language = lang,
                Path = projectService.GetDefaultFilePath(settings, lang)
            })
            .ToList();
    }


    /// <inheritdoc />
    public async Task<CloseResult> CloseProjectAsync(CancellationToken ct = default)
    {
        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await CloseProjectCoreAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task<CloseResult> CloseProjectCoreAsync(CancellationToken ct = default)
    {
        if (!IsProjectOpen)
            return CloseResult.Closed;

        // Flush pending edits to workspace so unsaved changes check is authoritative
        workspace?.CommitProjection(translationManagement.Translations);

        // If project has unsaved changes, prompt the user
        if (translationManagement.IsDirty || workspace?.IsDirty == true)
        {
            // Determine the user's choice — default to Save if no handler is set
            var choice = UnsavedChangesChoice.Save;
            if (_unsavedChangesHandler != null)
            {
                choice = await _unsavedChangesHandler.PromptAsync().ConfigureAwait(false);
            }

            switch (choice)
            {
                case UnsavedChangesChoice.Save:
                    var saveResult = await SaveProjectAsync(ct).ConfigureAwait(false);
                    if (saveResult.Status != ProjectSaveStatus.Success)
                    {
                        // Save failed — keep the project open so the user doesn't lose data
                        logger.LogWarning("Close cancelled: save failed with status {Status}", saveResult.Status);
                        return CloseResult.Cancelled;
                    }
                    break;

                case UnsavedChangesChoice.Discard:
                    // The user chose to throw the edits away, so the recovery draft must not bring them back
                    DeleteRecoveryDraft();
                    break;

                case UnsavedChangesChoice.Cancel:
                    return CloseResult.Cancelled;
            }
        }

        // Raise Closed event before cleanup (while ProjectPath is still available)
        var projectPath = _currentProject!.ProjectPath;
        ProjectChanged?.Invoke(this, new ProjectChangedEventArgs
        {
            ProjectPath = projectPath,
            ChangeType = ProjectChangeType.Closed
        });

        // Cleanup all project state
        await CleanupCurrentProjectAsync().ConfigureAwait(false);

        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Project closed: {ProjectPath}", projectPath);

        return CloseResult.Closed;
    }

    /// <inheritdoc />
    public async Task<bool> ReplaceConnectionAsync(string oldConnectionId, string newConnectionId, CancellationToken ct = default)
    {
        if (!IsProjectOpen || _currentProject is null || _sources is null) return false;
        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ct.ThrowIfCancellationRequested();
            // Flush pending edits to workspace so owned dirty entries are reconciled before replacing connection
            workspace?.CommitProjection(translationManagement.Translations);

            // The replacement keeps the old connection's owner and mapping under its new ID.
            var template = _currentProject.Sources.Find(c => c.Id == oldConnectionId)?.Clone() ?? new SourceConnectionSettings();
            if (string.IsNullOrWhiteSpace(newConnectionId))
                return string.IsNullOrWhiteSpace(oldConnectionId) || await _sources.RemoveAsync(oldConnectionId).ConfigureAwait(false);
            template.Id = newConnectionId;
            template.Name = null;
            return await _sources.ReplaceAsync(oldConnectionId, template, ct).ConfigureAwait(false);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    /// <summary>
    /// Cleans up the current project state without prompting for unsaved changes.
    /// Used internally when switching projects where the current one is not dirty.
    /// </summary>
    private async Task CleanupCurrentProjectAsync()
    {
        workspace?.BeginClosing();
        autoSave.Stop();
        StopDraftTimer();
        UnsubscribeFromFileWatcher();
        fileWatcher.Stop();
        // Source sessions end first, then plugin sessions, while the project is still the one they were activated for.
        await CloseSourcesAsync().ConfigureAwait(false);
        if (pluginActivation is not null && _currentProject is { } closing)
            await pluginActivation.CloseWorkspaceAsync(closing.ProjectPath).ConfigureAwait(false);

        workspace?.Close();
        _pendingRecovery = null;
        _interruptedSave = null;
        _diskBaseline = [];
        translationManagement.Clear();
        auditService.Clear();
        languageManagement.SetProjectSettings(null);
        _lastSavedSnapshot = [];
        _snapshotIndex = [];
        _currentProject = null;
    }

    public void Dispose() => Task.Run(() => DisposeAsync().AsTask()).GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        await _lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (IsProjectOpen)
            {
                await CleanupCurrentProjectAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            _lifecycleGate.Release();
            _lifecycleGate.Dispose();
        }
        GC.SuppressFinalize(this);
    }
}
