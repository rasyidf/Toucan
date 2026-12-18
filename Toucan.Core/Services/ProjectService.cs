using System.IO;
using Microsoft.Extensions.Logging;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Models;
using Toucan.Extensions;

namespace Toucan.Core.Services;

public class ProjectService(
    IFileService fileService,
    IEnumerable<ISaveStrategy> saveStrategies,
    ITranslationStrategyFactory strategyFactory,
    IProjectModeResolver modeResolver,
    ILogger<ProjectService> logger,
    IEnumerable<IProjectCompatibilityImporter>? compatibilityImporters = null,
    IEnumerable<Toucan.Core.Contracts.IFrameworkProfile>? frameworkProfiles = null,
    WorkspaceCapabilityResolver? capabilities = null,
    WorkspaceSourceLoader? sourceLoader = null,
    IRecoveryDraftService? recoveryDrafts = null,
    ILoggerFactory? loggerFactory = null) : IProjectService
{
    public ProjectService(IFileService fileService, IEnumerable<ISaveStrategy> saveStrategies)
        : this(fileService, saveStrategies,
            new TranslationStrategyFactory(saveStrategies, new List<ILoadStrategy>()),
            new ProjectModeResolver(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ProjectService>.Instance)
    { }

    /// <summary>A logger for a helper this service creates itself; silent when no factory was given (the short constructor, tests).</summary>
    private ILogger<T> LoggerFor<T>() => loggerFactory?.CreateLogger<T>() ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<T>.Instance;

    /// <inheritdoc />
    public void DetectFramework(ProjectSettings settings, string folder)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.SaveFormat = new FormatDetector(strategyFactory.SaveStrategies).Detect(folder);
        var profile = (frameworkProfiles ?? []).Where(p => p is Toucan.Core.Contracts.IFrameworkFeatures && strategyFactory.GetLoadStrategy(p.DefaultFormatId) is IResourceDiscoveryStrategy).OrderByDescending(p => p.DetectionScore(folder)).FirstOrDefault(p => p.DetectionScore(folder) > 0);
        if (profile is Toucan.Core.Contracts.IFrameworkFeatures features)
        {
            var resources = profile.DiscoverFiles(folder).Select(features.Describe).ToList();
            if (resources.Count > 0 && resources.All(r => strategyFactory.GetResourceLoadStrategy(r.FormatId) != null))
            {
                settings.Framework = profile.Id; settings.SaveFormat = profile.DefaultFormatId;
                settings.ResourceDocuments = resources.Select(r => new ResourceDocumentState { Resource = r }).ToList();
                settings.PrimaryLanguage = resources.First(r => r.Ownership == ResourceOwnership.GeneratedSource || resources.All(d => d.Ownership != ResourceOwnership.GeneratedSource)).Language;
                settings.Languages = resources.Select(r => r.Language).Distinct().ToList();
            }
        }
    }

    /// <summary>
    /// Formats whose folders open through document saving when no framework is set, so only edited values change in the file.
    /// Add a format here only with document fidelity fixtures and migration tests from its full-rewrite projects.
    /// </summary>
    /// <summary>
    /// The largest project Toucan 1.0 is measured to handle within its performance budgets (docs/performance.md); a larger one
    /// opens with a notice. Raise it with new measurements.
    /// </summary>
    public const int SupportedTranslations = 20_000;

    internal static readonly IReadOnlySet<string> DocumentSavingOnDetection = new HashSet<string>(FormatIds.Comparer) { FormatIds.Arb, FormatIds.JavaProperties, FormatIds.Namespaced };

    /// <param name="saved">Settings read from a manifest. Such a project switches only when every language it saved state for is a
    /// language the framework discovers, each in one document, so approvals and comments keyed by the old names are not orphaned.</param>
    private string? DocumentFramework(string? format, string folder, ProjectSettings? saved)
    {
        if (format is null || !DocumentSavingOnDetection.Contains(format) || capabilities is null) return null;
        var profile = (frameworkProfiles ?? []).Where(p => FormatIds.Comparer.Equals(p.DefaultFormatId, format) && p.DetectionScore(folder) > 0)
            .OrderByDescending(p => p.DetectionScore(folder))
            .FirstOrDefault(p => capabilities.Resolve(p.Id, format).UsesDocumentPersistence);
        if (profile is null || saved is null) return profile?.Id;
        var files = profile.DiscoverFiles(folder).ToList();
        var discovered = files.Select(f => f.Language).ToHashSet(StringComparer.Ordinal);
        var used = saved.Languages.Concat(saved.TranslationStates.Select(s => s.Language)).Distinct(StringComparer.Ordinal);
        // Older Toucan versions wrote extra copies of language files (en.properties beside messages_en.properties); with two
        // documents for one language, saved approvals and comments cannot be tied to one of them, so such a project keeps its saving.
        var oneDocumentPerLanguage = files.GroupBy(f => f.Language, StringComparer.Ordinal).All(g => g.Count() == 1);
        return oneDocumentPerLanguage && used.All(discovered.Contains) ? profile.Id : null;
    }

    public ProjectLoadResult LoadProject(string folder, IProgress<ScanProgress>? progress = null, CancellationToken ct = default)
    {
        using var _ = ScanContext.Begin(ct, progress);
        ct.ThrowIfCancellationRequested();
        var selectedFile = File.Exists(folder) ? Path.GetFullPath(folder) : null;
        if (selectedFile != null) folder = Path.GetDirectoryName(selectedFile)!;
        // An explicit file selection must never be replaced by another manifest in the same folder.
        var selectedImporter = selectedFile == null ? null : (compatibilityImporters ?? []).FirstOrDefault(i => i.FindProjects(folder).Any(f => Path.GetFullPath(f).Equals(selectedFile, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)));
        var settings = selectedImporter != null ? FromCompatibility(selectedImporter.Read(selectedFile!)) :
            selectedFile != null ? ProjectSettings.LoadFile(selectedFile) ?? throw new FormatException("The selected native project is invalid.") : ProjectSettings.LoadFrom(folder);
        var fromManifest = true;
        if (settings == null)
        {
            var projects = (compatibilityImporters ?? []).SelectMany(importer => importer.FindProjects(folder).Select(file => (Importer: importer, File: file))).ToList();
            if (projects.Count > 1) throw new FormatException("This folder has multiple migration projects. Import each project in its own folder.");
            if (projects.Count == 1) settings = FromCompatibility(projects[0].Importer.Read(projects[0].File));
            else
            {
                settings = ProjectSettings.CreateDefault(folder);
                DetectFramework(settings, folder);
                fromManifest = false;
            }
        }
        settings.ProjectPath = folder;
        settings.FrameworkOptions ??= new();
        settings.DefaultPathResolver = ResolveDefaultPath;
        if (settings.ResourceSchemaVersion != 1) throw new FormatException($"Resource schema {settings.ResourceSchemaVersion} is not supported.");

        if (settings.ResourceDocuments.Count == 0 && string.IsNullOrWhiteSpace(settings.Framework))
            settings.Framework = DocumentFramework(settings.SaveFormat, folder, fromManifest ? settings : null) ?? settings.Framework;

        WorkspaceSource? source = null;
        // Explicit resource mappings keep exact-file IO; convention discovery must not replace their locales or paths.
        if (settings.ResourceDocuments.Count == 0 && capabilities is not null && sourceLoader is not null && !string.IsNullOrWhiteSpace(settings.Framework))
        {
            var resolved = capabilities.Resolve(settings.Framework, settings.SaveFormat);
            if (resolved.UsesDocumentPersistence)
            {
                var draft = recoveryDrafts?.TryRead(folder)?.Workspace;
                var fallback = draft is not null && draft.Root == Path.GetFullPath(folder) && draft.FrameworkId == settings.Framework
                    && FormatIds.Comparer.Equals(draft.FormatId, settings.SaveFormat) ? draft.IdentityCheckpoint : null;
                source = sourceLoader.LoadAsync(folder, settings.Framework,
                    settings.SaveFormat, cancellationToken: ct, fallbackIdentityCheckpoint: fallback).GetAwaiter().GetResult();
            }
        }

        // Load translations using the detected/configured format
        var resourceAware = settings.ResourceDocuments.Count > 0 ||
            strategyFactory.GetResourceLoadStrategy(settings.SaveFormat) is IResourceDiscoveryStrategy;
        var translations = source is not null ? source.Units.Select(u => new TranslationItem
        {
            Namespace = string.Join('.', u.Namespace.Segments.Concat(u.KeyPath.Segments)),
            Language = u.Language,
            Value = u.Value,
            Comment = u.Comment,
            IsApproved = u.Metadata?.Approved ?? false,
            LastModifiedUtc = u.Metadata?.Modified,
            ApprovedAtUtc = u.Metadata?.ApprovedAt,
            ChangeType = u.Metadata?.ChangeType ?? ChangeType.DirectEdit,
            NeedsReview = (u.Metadata?.NeedsReview ?? false) && !(u.Metadata?.Approved ?? false),
            ReviewedSourceHash = u.Metadata?.ReviewedSourceHash,
            FormatData = WorkspaceService.FormatDataOf(u)?.ToDictionary(p => p.Key, p => p.Value)
        }).ToList() : (resourceAware ? LoadResources(settings, ct) : Load(folder, settings.SaveFormat, true, settings.InputEncoding));

        IReadOnlyList<string> mergeNotes = [];
        if (source is null && !resourceAware && strategyFactory.GetSaveStrategy(settings.SaveFormat) is { } legacyWriter
            && LegacyCopyMerge.Apply(legacyWriter, translations) is { } merged)
        {
            translations = merged.Items;
            settings.MergedLegacyCopies = [.. merged.Copies];
            mergeNotes = merged.Changes;
        }

        if (source is not null && settings.LanguageAliases is { Count: > 0 })
            throw new NotSupportedException("Document-aware projects require source language codes; alias migration must be explicit.");

        if (source is not null) source = ImportLegacyAnnotations(source, translations);

        IResourceMetadataAuthority? MetadataAuthority(TranslationItem item)
        {
            var resource = settings.ResourceDocuments.FirstOrDefault(d => d.Resource.Id == item.Identity?.ResourceId)?.Resource;
            // Document projects: a format that keeps comments in the file (ARB) owns them over saved project states.
            if (resource == null) return source is null ? null : strategyFactory.GetLoadStrategy(source.FormatId) as IResourceMetadataAuthority;
            return strategyFactory.GetResourceLoadStrategy(resource.FormatId) as IResourceMetadataAuthority;
        }
        var inlineComments = settings.TranslationStates.Count > 0
            ? translations.Where(i => MetadataAuthority(i)?.CommentsInResource == true).ToDictionary(i => i, i => i.Comment) : [];
        foreach (var importer in compatibilityImporters ?? []) importer.ApplyMetadata(settings.Compatibility, translations);
        foreach (var comment in inlineComments) comment.Key.Comment = comment.Value;
        // Apply language aliases
        if (settings.LanguageAliases is { Count: > 0 })
            foreach (var t in translations)
                if (settings.LanguageAliases.TryGetValue(t.Language, out var mapped))
                    t.Language = mapped;

        RestoreStates(settings, translations, MetadataAuthority);
        foreach (var item in translations)
        {
            var document = settings.ResourceDocuments.FirstOrDefault(d => d.Resource.Id == item.Identity?.ResourceId);
            if (document != null) item.Permissions = ResourcePermissionsFor(document.Resource);
        }
        if (resourceAware) ResourceJsonCodec.ResolveSelectors(translations);
        // Approvals follow the source text they were given for: withdraw those whose source changed outside Toucan.
        if (!string.IsNullOrEmpty(settings.PrimaryLanguage)) ReviewTracker.Reconcile(translations, settings.PrimaryLanguage);
        // Document projects open the workspace from source units, so carry the reconciled review state back to them.
        if (source is not null) source = WithReviewState(source, translations);

        // Backfill settings from loaded data if manifest was missing
        if (settings.Languages.Count == 0)
            settings.Languages = translations.ToLanguages().ToList();

        var warnings = settings.ImportDiagnostics.Select(d => $"{d.RelativePath} [{d.Field}]: {d.Message}").Concat(settings.ResourceDocuments.Where(d => d.Data.TryGetValue("yaml.unsafe", out var unsafeInput) && unsafeInput.ValueKind == System.Text.Json.JsonValueKind.String)
            .Select(d => $"{d.Resource.RelativePath}: saving is blocked: {d.Data["yaml.unsafe"].GetString()}")).ToList();
        if (translations.Count > SupportedTranslations)
            warnings.Add($"This project has {translations.Count:N0} translations. Toucan 1.0 is tested up to {SupportedTranslations:N0} "
                + "(for example 2,000 keys in 10 languages); larger projects open, but searching, editing and saving get slower, "
                + "and saving a very large project can run out of memory. Save often. See the performance page.");
        if (settings.MergedLegacyCopies.Count > 0)
            warnings.Insert(0, $"Toucan 0.23 saved copies of your language files ({string.Join(", ", settings.MergedLegacyCopies)}). "
                + "They are merged into the original files, and the next save moves the copies to .toucan/backup."
                + (mergeNotes.Count == 0 ? " Both had the same values." : " Differences:\n" + string.Join("\n", mergeNotes)));
        var strategy = strategyFactory.GetSaveStrategy(settings.SaveFormat);
        var unsupported = (source is null && settings.ResourceDocuments.Count == 0) ? strategy?.FindUnsupportedConstructs(folder) ?? [] : [];
        if (unsupported.Count > 0)
            warnings.Add($"These {strategy!.DisplayName} files contain content Toucan cannot write back: {string.Join("; ", unsupported)}. "
                + "You can edit and review, but saving is blocked to protect your files. Use Save As to write a copy.");

        return new ProjectLoadResult { Settings = settings, Translations = translations, Warnings = warnings, Source = source };
    }

    /// <summary>
    /// Copies review flags from <paramref name="translations"/> (built from <paramref name="source"/>'s units, in the same
    /// order) onto the units' metadata. Comments, timestamps and change types stay as the source recorded them.
    /// </summary>
    internal static WorkspaceSource WithReviewState(WorkspaceSource source, IReadOnlyList<TranslationItem> translations)
    {
        if (source.Units.Count != translations.Count)
            throw new InvalidOperationException("Loaded translations no longer match the document units they were read from.");
        var changed = false;
        var units = source.Units.Select((unit, i) =>
        {
            var item = translations[i];
            var current = unit.Metadata ?? new WorkspaceEntryMetadata(unit.EntryId, unit.Language, string.Empty, false, null, null, ChangeType.DirectEdit);
            var next = current with
            {
                Approved = item.IsApproved,
                ApprovedAt = item.IsApproved ? current.ApprovedAt : null,
                NeedsReview = item.NeedsReview && !item.IsApproved,
                ReviewedSourceHash = item.ReviewedSourceHash
            };
            if (next == current) return unit;
            changed = true;
            return unit with { Metadata = next.IsEmpty ? null : next };
        }).ToArray();
        return changed ? new(source.Root, source.FrameworkId, source.FormatId, source.Documents, units, source.IdentityCatalog, source.Artifacts) : source;
    }

    private WorkspaceSource ImportLegacyAnnotations(WorkspaceSource source, List<TranslationItem> translations)
    {
        if (source.Artifacts.Any(a => a.RelativePath == WorkspaceMetadataCodec.IdentityPath)) return source;
        var comments = new CommentPersistenceService(LoggerFor<CommentPersistenceService>(), strategyFactory);
        var legacy = translations.Select(t => new TranslationItem { Namespace = t.Namespace, Language = t.Language, Value = t.Value }).ToList();
        comments.LoadOlderSidecars(source.Root, source.FormatId, legacy);
        var audit = new AuditService(LoggerFor<AuditService>());
        audit.LoadFromSidecar(source.Root);
        var lookup = legacy.GroupBy(t => (t.Namespace, t.Language)).ToDictionary(g => g.Key, g => g.ToArray());
        var units = source.Units.Select(unit =>
        {
            if (unit.Metadata is not null || source.Artifacts.Any(a => a.RelativePath == WorkspaceMetadataCodec.EntryPath(unit.Binding.DocumentId))) return unit;
            var key = string.Join('.', unit.Namespace.Segments.Concat(unit.KeyPath.Segments));
            var matches = lookup[(key, unit.Language)]; var item = matches[0]; var history = audit.GetMetadata(item);
            if (matches.Length > 1 && (item.Comment.Length > 0 || history is not null))
                throw new InvalidOperationException("Legacy annotations have an ambiguous key; select their source document before migrating.");
            var metadata = new WorkspaceEntryMetadata(unit.EntryId, unit.Language, item.Comment, history?.ApprovedAtUtc is not null,
                history?.LastModifiedUtc, history?.ApprovedAtUtc, history?.ChangeType ?? ChangeType.DirectEdit);
            return unit with { Metadata = metadata.IsEmpty ? null : metadata };
        }).ToArray();
        return new(source.Root, source.FrameworkId, source.FormatId, source.Documents, units, source.IdentityCatalog, source.Artifacts);
    }

    private ResourcePermissions ResourcePermissionsFor(ResourceDescriptor resource) =>
        resource.Ownership != ResourceOwnership.User ? ResourcePermissions.Generated
        : strategyFactory.GetResourceLoadStrategy(resource.FormatId) is Toucan.Core.Contracts.IResourceCapabilities provider
            ? provider.Permissions(resource) : ResourcePermissions.Editable;

    internal static void RestoreStates(ProjectSettings settings, IEnumerable<TranslationItem> translations, Func<TranslationItem, IResourceMetadataAuthority?>? metadataAuthority = null)
    {
        var states = settings.TranslationStates.ToDictionary(s => (s.Language, s.Key));
        var identities = settings.TranslationStates.Where(s => s.Identity != null)
            .GroupBy(s => (s.Language, s.Identity!.Address)).ToDictionary(g => g.Key, g => g.First());
        foreach (var item in translations)
            if ((item.Identity != null && identities.TryGetValue((item.Language, item.Identity.Address), out var state)) ||
                // An entry without an identity (document projects) takes a state by language and key, even one saved with an
                // identity by an exact-resource project (0.24 i18next projects, which open through document saving since 0.25).
                (states.TryGetValue((item.Language, item.Namespace), out state) && (state.Identity is null || item.Identity is null)))
            {
                if (state.Identity is { } identity && item.Identity is not null)
                {
                    item.Identity = identity;
                    item.Namespace = identity.Selector;
                }
                var authority = metadataAuthority?.Invoke(item);
                if (authority?.CommentsInResource != true) item.Comment = state.Comment;
                item.IsApproved = state.Approved;
                item.NeedsReview = state.NeedsReview && !state.Approved;
                item.ReviewedSourceHash = state.ReviewedSourceHash;
                foreach (var entry in state.Data.Where(p => (item.Identity is null || p.Key != NestedJsonParser.JsonScalarKey) && authority?.OwnsMetadata(p.Key) != true))
                    (item.FormatData ??= new())[entry.Key] = entry.Value;
            }
    }

    public static ResourceOptions EffectiveOptions(ProjectSettings settings) => ResourceOptions.Resolve(settings.ResourceOptions,
        new ResourceOptions
        {
            InputEncoding = settings.InputEncoding,
            OutputEncoding = settings.TextEncoding,
            SaveEmptyTranslations = settings.SaveEmptyTranslations,
            Newline = settings.LineEnding switch
            {
                null => null,
                "LF" => ResourceNewline.Lf,
                "CRLF" => ResourceNewline.CrLf,
                _ => throw new FormatException("[lineEnding]: unsupported project newline override.")
            }
        }, null, null);

    private static ProjectSettings FromCompatibility(CompatibilityProject imported) => new()
    {
        ImportDiagnostics = imported.Diagnostics,
        Name = imported.Name,
        ProjectPath = imported.ProjectPath,
        Framework = imported.Framework,
        SaveFormat = imported.SaveFormat,
        PrimaryLanguage = imported.PrimaryLanguage,
        Languages = imported.Languages,
        TranslationPackages = imported.TranslationPackages,
        ResourceDocuments = imported.ResourceDocuments,
        ResourceOptions = imported.ResourceOptions,
        Compatibility = imported.Compatibility,
        SaveEmptyTranslations = imported.SaveEmptyTranslations,
        InputEncoding = imported.InputEncoding,
        TranslationOrder = imported.TranslationOrder,
        CopyTemplates = imported.CopyTemplates
    };

    public ProjectSettings CreateProject(string folder, IEnumerable<string> languages, string formatId = FormatIds.Json, bool createManifest = true, string? name = null)
    {
        Directory.CreateDirectory(folder);

        var langList = languages.ToList();
        foreach (var language in langList)
            CreateLanguage(folder, language, formatId);

        var settings = new ProjectSettings
        {
            Name = name ?? Path.GetFileName(folder),
            ProjectPath = folder,
            PrimaryLanguage = langList.FirstOrDefault() ?? "en-US",
            Languages = langList,
            SaveFormat = formatId,
            DefaultPathResolver = ResolveDefaultPath
        };

        if (createManifest)
            settings.Save();

        return settings;
    }

    public void Save(ProjectSettings project, List<NsTreeItem> items, IEnumerable<TranslationItem> translations)
    {
        var list = translations as IReadOnlyCollection<TranslationItem> ?? translations.ToList();
        var planned = PlanNewEntries(project, list);
        SaveTransaction? transaction = null;
        try
        {
            var resources = ResolveResourceDestinations(project);
            if (resources.Count > 0)
                transaction = SaveTransaction.BeginIfNeeded(project.ProjectPath, resources.Select(r => r.Path).Append(Path.Combine(project.ProjectPath, "toucan.tproj")));
            SavePlannedResources(project, items, list, resources, transaction);
        }
        catch
        {
            Unplan(project, list, planned);
            transaction?.Rollback();
            throw;
        }
    }

    void IProjectService.SavePlannedResources(ProjectSettings project, IReadOnlyCollection<TranslationItem> translations,
        IReadOnlyList<(ResourceDocumentState Document, string Path)> resources) => SavePlannedResources(project, translations, resources);

    protected void SavePlannedResources(ProjectSettings project, IReadOnlyCollection<TranslationItem> translations,
        IReadOnlyList<(ResourceDocumentState Document, string Path)> resources) => SavePlannedResources(project, [], translations, resources, null);

    private void SavePlannedResources(ProjectSettings project, List<NsTreeItem> items, IReadOnlyCollection<TranslationItem> translations,
        IReadOnlyList<(ResourceDocumentState Document, string Path)> resources, SaveTransaction? transaction)
    {
        var snapshots = resources.Select(r => (r.Document, r.Document.Resource, r.Document.DetectedOptions,
            Data: new Dictionary<string, System.Text.Json.JsonElement>(r.Document.Data))).ToList();
        try
        {
            SaveProject(project, items, translations, resources);
            transaction?.Commit();
        }
        catch
        {
            foreach (var snapshot in snapshots)
            {
                snapshot.Document.Data = snapshot.Data;
                snapshot.Document.Resource = snapshot.Resource;
                snapshot.Document.DetectedOptions = snapshot.DetectedOptions;
            }
            throw;
        }
    }

    /// <summary>
    /// Gives every new key a resource file, adding the files planned for it (see <see cref="ResourceRouting"/>). Returns the
    /// document count before planning, for <see cref="Unplan"/>. Throws, with nothing planned, when a key fits no file.
    /// </summary>
    internal static int PlanNewEntries(ProjectSettings project, IEnumerable<TranslationItem> translations)
    {
        var planned = project.ResourceDocuments.Count;
        if (planned == 0) return planned;
        try { BindNewEntries(project, translations); }
        catch { Unplan(project, translations, planned); throw; }
        return planned;
    }

    /// <summary>
    /// Files planned for new keys are part of the project only once a save succeeds: forgets them, and the keys bound to
    /// them, so the next save plans again.
    /// </summary>
    internal static void Unplan(ProjectSettings project, IEnumerable<TranslationItem> translations, int planned)
    {
        if (project.ResourceDocuments.Count <= planned) return;
        var removed = project.ResourceDocuments.Skip(planned).Select(d => d.Resource.Id).ToHashSet(StringComparer.Ordinal);
        project.ResourceDocuments.RemoveRange(planned, project.ResourceDocuments.Count - planned);
        foreach (var item in translations.Where(t => t.Identity is { } identity && removed.Contains(identity.ResourceId))) item.Identity = null;
    }

    private void SaveProject(ProjectSettings project, List<NsTreeItem> items, IEnumerable<TranslationItem> translations,
        IReadOnlyList<(ResourceDocumentState Document, string Path)> resources)
    {
        if (project.ResourceSchemaVersion != 1) throw new FormatException("Cannot overwrite an unsupported resource schema.");
        var toSave = translations.ToList();
        // Reverse alias mapping for file output
        if (project.LanguageAliases is { Count: > 0 })
        {
            // Build reverse map safely (last alias wins if multiple map to same file code)
            var reverse = new Dictionary<string, string>();
            foreach (var kv in project.LanguageAliases)
                reverse[kv.Value] = kv.Key;

            var list = toSave;
            foreach (var t in list)
                if (reverse.TryGetValue(t.Language, out var fileCode))
                    t.Language = fileCode;
            toSave = list;
        }

        try
        {
            Save(project.ProjectPath, project.SaveFormat, items, toSave, project.SaveEmptyTranslations ?? true, project.ResourceOptions.Layout == ResourceLayout.Literal ? "flat" : null, project, resources);
            if (project.ResourceDocuments.Count == 0 && FormatIds.TryGetStyle(project.SaveFormat, out _) && (project.TextEncoding != null || project.LineEnding != null))
            {
                var files = toSave.ToLanguages().SelectMany(lang => GetLanguageFiles(project, lang));
                foreach (var file in files.Distinct(StringComparer.Ordinal))
                {
                    var utf8Properties = toSave.Any(i => i.FormatData?.GetValueOrDefault("properties.encoding") == "UTF-8" &&
                        Path.GetFullPath(Path.Combine(project.ProjectPath, i.FormatData.GetValueOrDefault("properties.file") ?? i.Language + ".properties")) == Path.GetFullPath(file));
                    ProjectTextFormat.Apply(file, project.TextEncoding, project.LineEnding,
                        project.SaveFormat == FormatIds.JavaProperties && !utf8Properties ? System.Text.Encoding.Latin1 : null);
                }
            }
        }
        finally
        {
            // Restore display codes for in-memory state, also when the write failed
            if (project.LanguageAliases is { Count: > 0 })
                foreach (var t in (IEnumerable<TranslationItem>)toSave)
                    if (project.LanguageAliases.TryGetValue(t.Language, out var mapped))
                        t.Language = mapped;
        }

        foreach (var importer in compatibilityImporters ?? []) importer.CaptureMetadata(project.Compatibility, toSave);
        project.TranslationStates = toSave.GroupBy(i => (i.Language, i.Namespace)).Select(g => g.First())
            .Select(i => new TranslationState
            {
                Identity = i.Identity,
                Language = i.Language,
                Key = i.Namespace,
                Comment = i.Comment,
                Approved = i.IsApproved,
                NeedsReview = i.NeedsReview,
                ReviewedSourceHash = i.ReviewedSourceHash,
                Data = i.FormatData?.Where(p => i.Identity is null || p.Key != NestedJsonParser.JsonScalarKey)
                    .ToDictionary(p => p.Key, p => p.Value) ?? []
            }).ToList();
        // Update project manifest with current language list
        project.Languages = project.ResourceDocuments.Count > 0
            ? project.ResourceDocuments.Select(d => project.LanguageAliases?.GetValueOrDefault(d.Resource.Language) ?? d.Resource.Language).Distinct().ToList()
            : toSave.ToLanguages().ToList();
        project.Save();
    }

    public void CreateLanguage(string folder, string language, string formatId = FormatIds.Json)
    {
        var translations = new List<TranslationItem>
        {
            new() { Namespace = "app", Value = string.Empty, Language = language }
        };

        var context = new SaveContext
        {
            LanguageDictionary = new Dictionary<string, IEnumerable<TranslationItem>> { { language, translations } },
            NsTreeItems = [],
            Languages = [language]
        };

        var strategy = strategyFactory.GetSaveStrategy(formatId);
        if (strategy != null)
            strategy.Save(folder, context);
        else if (!FormatIds.TryGetStyle(formatId, out _))
            throw new FormatUnavailableException(formatId);
        else
            fileService.Save(folder, language + ".json", new Dictionary<string, string> { { "app", "" } });
    }

    public List<TranslationItem> Load(string folder)
    {
        return Load(folder, FormatIds.Json);
    }

    private List<TranslationItem> Load(string folder, string formatId, bool useManifest = true, string? inputEncoding = null)
    {
        if (string.IsNullOrEmpty(folder)) return [];

        var strategy = strategyFactory.GetLoadStrategy(formatId);

        // A format we know nothing about (e.g. its plugin is missing) must not fall through to the manifest or
        // JSON loaders: they would misread the files, and a later save could overwrite them.
        // Built-in formats without a loader keep the legacy JSON fallback below.
        if (strategy == null && !FormatIds.TryGetStyle(formatId, out _))
            throw new FormatUnavailableException(formatId);

        var variant = modeResolver.Resolve(folder);
        if (useManifest && formatId == FormatIds.Json && variant == ProjectTypeVariant.ConfigManifest)
        {
            var loader = strategyFactory.GetManifestLoadStrategy();
            if (loader != null)
            {
                var items = loader.Load(folder).ToList();
                if (items.Count > 0) return items;
            }
        }

        // Use the detected format's load strategy (not just Json fallback)
        if (strategy != null) return strategy.Load(folder, inputEncoding).ToList();

        // Final fallback: try Json
        return (strategyFactory.GetLoadStrategy(FormatIds.Json)?.Load(folder) ?? []).ToList();
    }

    public void Save(string path, string formatId, List<NsTreeItem> items, IEnumerable<TranslationItem> translations)
        => Save(path, formatId, items, translations, true, null);

    private void Save(string path, string formatId, List<NsTreeItem> items, IEnumerable<TranslationItem> translations, bool saveEmpty, string? jsonLayout,
        ProjectSettings? project = null, IReadOnlyList<(ResourceDocumentState Document, string Path)>? resources = null)
    {
        resources ??= [];
        var strategy = strategyFactory.GetSaveStrategy(formatId)
            ?? throw new FormatUnavailableException(formatId);

        // Saving rewrites the files; refuse when that would silently drop content the format cannot write back.
        if (resources.Count == 0 && Directory.Exists(path) && strategy.FindUnsupportedConstructs(path) is { Count: > 0 } unsafeConstructs)
            throw new FormatSaveBlockedException(formatId, unsafeConstructs);

        var context = new SaveContext
        {
            ResourceOptions = project is not null ? EffectiveOptions(project) : new(),
            SaveEmptyTranslations = saveEmpty,
            JsonLayout = jsonLayout,
            LanguageDictionary = translations.ToLanguageDictionary(),
            NsTreeItems = items ?? [],
            Languages = translations.ToLanguages().ToList()
        };

        if (resources.Count == 0) { strategy.Save(path, context); return; }
        // Check that the format writer will resolve the same destination that the journal protects.
        foreach (var (doc, destination) in resources)
        {
            var current = ResourceFilePath.Resolve(path, doc.Resource.RelativePath);
            if (!string.Equals(current, destination, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new IOException($"The save destination for '{doc.Resource.RelativePath}' changed while preparing the save.");
            var resolvedOptions = ResourceOptions.Resolve(doc.Resource.Options, context.ResourceOptions, doc.DetectedOptions, null);
            ResourceText.Validate(resolvedOptions, doc.Resource.RelativePath);
            if (strategyFactory.GetResourceSaveStrategy(doc.Resource.FormatId) is null)
                throw new FormatException($"{doc.Resource.RelativePath} [format]: exact writing is unsupported for '{doc.Resource.FormatId}'.");
        }
        var entries = context.LanguageDictionary.Values.SelectMany(v => v).ToList();
        foreach (var (doc, _) in resources)
        {
            var result = strategyFactory.WriteResource(new(path, doc, entries.Where(i => i.Identity?.ResourceId == doc.Resource.Id).ToList(),
                ResourceOptions.Resolve(context.ResourceOptions, new ResourceOptions { SaveEmptyTranslations = context.SaveEmptyTranslations }, null, null)));
            if (result.Diagnostics.Any(d => d.Severity == ResourceDiagnosticSeverity.Error))
                throw new FormatException(string.Join("; ", result.Diagnostics.Select(d => $"{d.RelativePath} [{d.Field}]: {d.Message}")));
        }
    }

    public string GetDefaultFilePath(ProjectSettings settings, string language) =>
        settings.LanguageFilePaths?.TryGetValue(language, out var custom) == true
            ? custom
            : ResolveDefaultPath(settings.SaveFormat, language);

    internal static IReadOnlyList<(ResourceDocumentState Document, string Path)> ResolveResourceDestinations(ProjectSettings settings) =>
        settings.ResourceDocuments.Select(d => (d, ResourceFilePath.Resolve(settings.ProjectPath, d.Resource.RelativePath))).ToList();

    public IReadOnlyList<string> GetLanguageFiles(ProjectSettings settings, string language)
    {
        if (settings.ResourceDocuments.Count > 0)
            return settings.ResourceDocuments.Where(d => d.Resource.Language == language)
                .Select(d => ResourceFilePath.Resolve(settings.ProjectPath, d.Resource.RelativePath)).ToList();
        if (settings.LanguageFilePaths?.TryGetValue(language, out var custom) == true)
            return [Path.IsPathRooted(custom) ? custom : Path.Combine(settings.ProjectPath, custom.Replace('/', Path.DirectorySeparatorChar))];

        var strategy = strategyFactory.GetSaveStrategy(settings.SaveFormat);
        return strategy?.LanguageFiles(settings.ProjectPath, language)
            ?? [Path.Combine(settings.ProjectPath, language + ".json")];
    }

    private string ResolveDefaultPath(string formatId, string language) =>
        strategyFactory.GetSaveStrategy(formatId)?.DefaultFilePath(language) ?? $"{language}.json";

    private List<TranslationItem> LoadResources(ProjectSettings settings, CancellationToken ct)
    {
        var resources = settings.ResourceDocuments.Select(d => d.Resource).ToList();
        if (resources.Count == 0 && settings.TranslationPackages.Count > 0)
            resources = settings.TranslationPackages.SelectMany(p => p.TranslationUrls.Select(u => new ResourceDescriptor
            {
                Id = u.Path.Replace('\\', '/'),
                RelativePath = u.Path,
                Package = p.Name,
                Language = u.Language,
                FormatId = settings.SaveFormat,
                SelectorPrefix = settings.TranslationPackages.Count > 1 ? ResourceEntryOperations.Escape(p.Name) + "." : "",
                Options = settings.ResourceOptions
            })).ToList();
        if (strategyFactory.GetLoadStrategy(settings.SaveFormat) is IResourceDiscoveryStrategy discovery)
        {
            if (resources.Count == 0) resources = discovery.DiscoverResources(settings.ProjectPath).ToList();
            else resources = Refresh(settings, resources, discovery);
        }
        var previous = settings.ResourceDocuments.ToDictionary(d => d.Resource.Id);
        var documents = new List<ResourceDocumentState>();
        var result = new List<TranslationItem>();
        foreach (var resource in resources)
        {
            ResourceReadResult loaded;
            try { loaded = strategyFactory.ReadResource(new ResourceReadRequest(settings.ProjectPath, resource, EffectiveOptions(settings), ct)); }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or System.Xml.XmlException or FormatException or FileNotFoundException && SaveTransaction.FindInterrupted(settings.ProjectPath) != null)
            {
                // An interrupted write must still open far enough to offer journal restoration.
                loaded = new ResourceReadResult([], new ResourceDocumentState { Resource = resource }, []);
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or System.Xml.XmlException or FormatException or IOException or ArgumentException or System.Text.DecoderFallbackException)
            {
                throw new CompatibilityImportException([new ResourceDiagnostic("resource.content-invalid", ex.Message,
                    ResourceDiagnosticSeverity.Error, resource.RelativePath, "content")]);
            }
            if (loaded.Diagnostics.Any(d => d.Severity == ResourceDiagnosticSeverity.Error) || loaded.Document is null)
                throw new FormatException(string.Join("; ", loaded.Diagnostics.Select(d => $"{d.RelativePath} [{d.Field}]: {d.Message}")));
            var document = loaded.Document;
            if (previous.TryGetValue(resource.Id, out var old))
            {
                document.ExtensionData = old.ExtensionData;
                foreach (var pair in old.Data.Where(p => !document.Data.ContainsKey(p.Key))) document.Data[pair.Key] = pair.Value;
            }
            documents.Add(document);
            foreach (var item in loaded.Entries)
            {
                var data = item.FormatData ??= new();
                if (resource.FormatId == FormatIds.Json) data["json.file"] = resource.RelativePath;
                result.Add(item);
            }
        }
        ResourceJsonCodec.ResolveSelectors(result);
        settings.ResourceDocuments = documents;
        if (settings.Languages.Count == 0) settings.Languages = resources.Select(r => r.Language).Distinct().ToList();
        return result;
    }

    /// <summary>
    /// The saved file list brought up to date with the folder: files deleted since are dropped (with a warning), and a
    /// file added since joins when it fits a file the project has, the same file in another language (<c>fr.json</c>
    /// beside <c>en.json</c>, <c>en-review/common.json</c> beside <c>en/common.json</c>) or a new namespace beside a
    /// language's files (<c>en/extra.json</c>). Other JSON in the folder, and files detached in Project Properties,
    /// stay out.
    /// </summary>
    private static List<ResourceDescriptor> Refresh(ProjectSettings settings, List<ResourceDescriptor> resources, IResourceDiscoveryStrategy discovery)
    {
        // An interrupted save may have left a file missing on purpose: it is restored from the journal, not dropped.
        if (SaveTransaction.FindInterrupted(settings.ProjectPath) != null) return resources;
        var kept = new List<ResourceDescriptor>();
        foreach (var resource in resources)
        {
            if (File.Exists(ResourceFilePath.Resolve(settings.ProjectPath, resource.RelativePath))) { kept.Add(resource); continue; }
            settings.ImportDiagnostics.Add(new ResourceDiagnostic("resource.missing", "The file is gone and was removed from the project.",
                ResourceDiagnosticSeverity.Warning, resource.RelativePath, "file"));
        }
        if (kept.Count == 0) return resources;
        var detached = settings.DetachedResources ?? [];
        foreach (var found in discovery.DiscoverResources(settings.ProjectPath))
        {
            if (kept.Any(r => ResourceRouting.SamePath(r.RelativePath, found.RelativePath)) || detached.Any(d => ResourceRouting.SamePath(d, found.RelativePath))) continue;
            var folder = Path.GetDirectoryName(found.RelativePath.Replace('\\', '/')) ?? "";
            var fits = kept.Any(r => ResourceRouting.ForLanguage(r, found.Language) is { } path && ResourceRouting.SamePath(path, found.RelativePath)
                || r.Language == found.Language && found.SelectorPrefix.Length > 0 && string.Equals(Path.GetDirectoryName(r.RelativePath.Replace('\\', '/')) ?? "", folder, StringComparison.Ordinal));
            if (!fits) continue;
            kept.Add(found);
            if (!settings.Languages.Contains(found.Language, StringComparer.OrdinalIgnoreCase)) settings.Languages.Add(found.Language);
        }
        return kept;
    }

    /// <summary>
    /// The shape a file planned on save starts with: the key layout and text style of the same namespace in another
    /// language, else of this language's other files, else of any file in the same format.
    /// </summary>
    private static ResourceOptions ShapeLike(ProjectSettings settings, ResourceDescriptor resource)
    {
        var documents = settings.ResourceDocuments.Where(d => d.Resource.FormatId == resource.FormatId && d.Resource.Id != resource.Id).ToList();
        var like = documents.FirstOrDefault(d => d.Resource.Package == resource.Package && d.DetectedOptions.Layout is not null)
            ?? documents.FirstOrDefault(d => d.Resource.Language == resource.Language && d.DetectedOptions.Layout is not null)
            ?? documents.FirstOrDefault(d => d.DetectedOptions.Layout is not null)
            ?? documents.FirstOrDefault();
        return like is null ? new() : new()
        {
            Layout = like.DetectedOptions.Layout,
            Indent = like.DetectedOptions.Indent,
            Newline = like.DetectedOptions.Newline,
            UnicodeEscapes = like.DetectedOptions.UnicodeEscapes,
        };
    }

    private static void BindNewEntries(ProjectSettings settings, IEnumerable<TranslationItem> entries)
    {
        var all = entries.ToList();
        foreach (var item in all.Where(i => i.Identity is null || !settings.ResourceDocuments.Any(d => d.Resource.Id == i.Identity.ResourceId)))
        {
            if (item.Identity is { ResourceId.Length: > 0 }) throw new InvalidOperationException("The entry's resource destination is not registered in this project.");
            if (ResourceRouting.Destination(settings, item.Namespace, item.Language, out var created) is not { } resource)
                throw new InvalidOperationException(ResourceRouting.Namespaces(settings) is { Count: > 0 } namespaces
                    ? $"No file can hold the key '{item.Namespace}' ({item.Language}). Start it with a namespace: {string.Join(", ", namespaces.Take(8))}."
                    : $"No file can hold the key '{item.Namespace}' ({item.Language}).");
            // The namespace exists in other languages only, or is new: its file for this language is written on save.
            if (created) settings.ResourceDocuments.Add(new ResourceDocumentState { Resource = resource, DetectedOptions = ShapeLike(settings, resource) });
            var detected = settings.ResourceDocuments.FirstOrDefault(d => d.Resource.Id == resource.Id)?.DetectedOptions;
            var key = item.Namespace.StartsWith(resource.SelectorPrefix, StringComparison.Ordinal) ? item.Namespace[resource.SelectorPrefix.Length..] : item.Namespace;
            var source = all.FirstOrDefault(i => i.Namespace == item.Namespace && i.Identity?.Package == resource.Package)?.Identity;
            item.Identity = new ResourceEntryIdentity
            {
                ResourceId = resource.Id,
                Package = resource.Package,
                PackagePrefix = resource.SelectorPrefix,
                Selector = item.Namespace,
                Path = source is not null ? [.. source.Path] : ResourceText.NewPath(key, ResourceOptions.Resolve(resource.Options, EffectiveOptions(settings), detected, null), resource.FormatId is FormatIds.Arb or FormatIds.JavaProperties or FormatIds.Resx)
            };
        }
    }

}
