using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Toucan.Core.Contracts;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Models;
using Toucan.Core.Services;
using Toucan.Core.Tests.Formats;
using Toucan.Core.Plugins;
using Toucan.Plugins;
using Xunit;

namespace Toucan.Core.Tests;

/// <summary>Failure scenarios for saving: nothing is lost, nothing unsaved is reported as saved.</summary>
public sealed class SaveRecoveryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("toucan-recovery-").FullName;
    private readonly string _project;
    private readonly string _drafts;
    private readonly List<ValidationResult> _findings = [];

    public SaveRecoveryTests()
    {
        _project = Path.Combine(_root, "project");
        _drafts = Path.Combine(_root, "drafts");
        Directory.CreateDirectory(_project);
        new ProjectService(new FileService(NullLogger<FileService>.Instance), FormatTestHost.SaveStrategies, FormatTestHost.Factory,
                new ProjectModeResolver(), NullLogger<ProjectService>.Instance)
            .CreateProject(_project, ["en", "de"], FormatIds.Json);
        File.WriteAllText(Path.Combine(_project, "en.json"), "{\n  \"app\": { \"title\": \"Hello\", \"bye\": \"Bye\" }\n}\n");
        File.WriteAllText(Path.Combine(_project, "de.json"), "{\n  \"app\": { \"title\": \"Hallo\", \"bye\": \"Tschüss\" }\n}\n");
    }

    public void Dispose()
    {
        // Undo a read-only folder from the permission test so cleanup can proceed.
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(_project, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Directory.Delete(_root, recursive: true);
    }

    private sealed class Session
    {
        public required ProjectLifecycleService Lifecycle { get; init; }
        public required TranslationManagementService Store { get; init; }
        public required RecoveryDraftService Drafts { get; init; }
        public required IFileWatcherService Watcher { get; init; }
        public required WorkspaceService Workspace { get; init; }
    }

    private async Task<Session> OpenAsync(UnsavedChangesChoice onClose = UnsavedChangesChoice.Save, bool mergeExternalChanges = false,
        Toucan.Core.Plugins.IPluginActivationService? activation = null, Action<Session>? beforeOpen = null,
        ProjectOpenStatus expectedStatus = ProjectOpenStatus.Success, CancellationToken ct = default)
    {
        var store = new TranslationManagementService(Substitute.For<IUndoRedoService>());
        var projects = new ProjectService(new FileService(NullLogger<FileService>.Instance), FormatTestHost.SaveStrategies, FormatTestHost.Factory,
            new ProjectModeResolver(), NullLogger<ProjectService>.Instance);
        var watcher = Substitute.For<IFileWatcherService>();
        var validation = Substitute.For<IValidationPipeline>();
        validation.RunAll(Arg.Any<ValidationContext>()).Returns(_ => _findings.ToList());
        var unsaved = Substitute.For<IUnsavedChangesHandler>();
        unsaved.PromptAsync().Returns(_ => Task.FromResult(onClose));
        var drafts = new RecoveryDraftService(_drafts);
        var external = Substitute.For<IExternalChangeHandler>();
        var workspace = new WorkspaceService(store, validation);
        external.PromptAsync().Returns(Task.FromResult(ExternalChangeChoice.Merge));
        var lifecycle = new ProjectLifecycleService(projects, store, watcher, validation, Substitute.For<IAutoSaveService>(),
            mergeExternalChanges ? new DiffMergeEngine() : Substitute.For<IDiffMergeEngine>(), Substitute.For<IAuditService>(), Substitute.For<IRecentProjectService>(),
            new CommentPersistenceService(NullLogger<CommentPersistenceService>.Instance, FormatTestHost.Factory),
            new LanguageManagementService(store, projects, watcher, NullLogger<LanguageManagementService>.Instance),
            unsaved, external, NullLogger<ProjectLifecycleService>.Instance, drafts, activation, workspace);
        var session = new Session { Lifecycle = lifecycle, Store = store, Drafts = drafts, Watcher = watcher, Workspace = workspace };
        beforeOpen?.Invoke(session);
        Assert.Equal(expectedStatus, (await lifecycle.OpenProjectAsync(_project, ct: ct)).Status);
        return session;
    }

    [Fact]
    public async Task PluginsActivateWhenTheProjectOpensAndEndWhenItCloses()
    {
        var activation = Substitute.For<Toucan.Core.Plugins.IPluginActivationService>();
        activation.OpenWorkspaceAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Toucan.Core.Plugins.ActivationResult>>([]));
        var s = await OpenAsync(UnsavedChangesChoice.Discard, activation: activation);

        await activation.Received(1).OpenWorkspaceAsync(s.Lifecycle.CurrentProject!.ProjectPath, Arg.Any<CancellationToken>());
        await activation.DidNotReceive().CloseWorkspaceAsync(Arg.Any<string>());

        var path = s.Lifecycle.CurrentProject.ProjectPath;
        await s.Lifecycle.CloseProjectAsync();

        await activation.Received(1).CloseWorkspaceAsync(path);
    }

    private static TranslationItem Item(Session s, string language, string key) =>
        s.Store.Translations.Single(t => t.Language == language && t.Namespace == key);

    private string Read(string file) => File.ReadAllText(Path.Combine(_project, file));

    private sealed class LifecycleProbe(Func<IPluginActivationContext, CancellationToken, Task> activate,
        Func<IPluginActivationContext, ValueTask>? dispose = null, PluginLifetime lifetime = PluginLifetime.Workspace) : IPluginActivator
    {
        public PluginLifetime Lifetime => lifetime;
        public async Task<IAsyncDisposable?> ActivateAsync(IPluginActivationContext context, CancellationToken cancellationToken)
        {
            await activate(context, cancellationToken);
            return new ProbeSession(context, dispose);
        }
        private sealed class ProbeSession(IPluginActivationContext context, Func<IPluginActivationContext, ValueTask>? dispose) : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => dispose?.Invoke(context) ?? ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task ActivatorsReadAndEditCoreStateBeforeTheDesktopOpensAndReadItDuringTeardown()
    {
        Session? opening = null;
        var disposed = false;
        var probe = new LifecycleProbe(async (_, ct) =>
        {
            var workspace = opening!.Workspace;
            var snapshot = await workspace.SnapshotAsync(ct);
            Assert.Equal(_project, snapshot!.WorkspaceId);
            Assert.Equal("Hello", snapshot.Find("app.title", "en")!.Value);
            Assert.True((await workspace.ApplyAsync("probe", new WorkspaceEdit().SetValue("app.title", "en", "Activated"), ct)).Applied);
        }, async context =>
        {
            Assert.True(context.Scope.IsCancellationRequested);
            Assert.True(opening!.Workspace.IsOpen);
            Assert.NotNull(await opening.Workspace.SnapshotAsync());
            Assert.False((await opening.Workspace.ApplyAsync("probe", new WorkspaceEdit().SetValue("app.title", "en", "Too late"))).Applied);
            disposed = true;
        });
        await using var activation = new PluginActivationService([new("probe", "workspace", probe)]);
        var session = await OpenAsync(UnsavedChangesChoice.Discard, activation: activation, beforeOpen: s => opening = s);
        Assert.Equal("Activated", Item(session, "en", "app.title").Value);
        Assert.True(session.Workspace.IsDirty);
        await session.Lifecycle.CloseProjectAsync();
        Assert.True(disposed);
        Assert.False(session.Workspace.IsOpen);
        Assert.Empty(session.Store.Translations);
    }

    [Fact]
    public async Task CancelledActivationUnwindsBothPluginScopeAndCoreState()
    {
        using var cancellation = new CancellationTokenSource();
        var probe = new LifecycleProbe(async (_, _) => await cancellation.CancelAsync());
        await using var activation = new PluginActivationService([new("probe", "workspace", probe)]);
        var session = await OpenAsync(activation: activation, expectedStatus: ProjectOpenStatus.Cancelled, ct: cancellation.Token);
        Assert.False(activation.IsWorkspaceOpen(_project));
        Assert.False(session.Workspace.IsOpen);
        Assert.False(session.Lifecycle.IsProjectOpen);
        Assert.Empty(session.Store.Translations);
    }

    [Fact]
    public async Task CancelledClosePreservesPluginScopeAndStructuralUndo()
    {
        await using var activation = new PluginActivationService([]);
        var session = await OpenAsync(UnsavedChangesChoice.Cancel, activation: activation);
        await session.Workspace.ApplyAsync("probe", new WorkspaceEdit().DeleteKey("app"));
        Assert.True(session.Workspace.IsDirty);
        Assert.False(session.Store.IsDirty);
        Assert.Equal(CloseResult.Cancelled, await session.Lifecycle.CloseProjectAsync());
        Assert.True(activation.IsWorkspaceOpen(_project));
        Assert.True(session.Workspace.Undo());
        Assert.False(session.Workspace.IsDirty);
        Assert.False(session.Store.IsDirty);
        await session.Lifecycle.CloseProjectAsync();
    }

    [Fact]
    public async Task SaveAsChangesPluginWorkspaceScopeAndSessionIdentity()
    {
        await using var activation = new PluginActivationService([]);
        var session = await OpenAsync(activation: activation);
        var before = (await session.Workspace.SnapshotEntriesAsync())!;
        await activation.OpenConnectionAsync(_project, "remote", "sample.connector");
        var target = Path.Combine(_root, "copy");
        Assert.Equal(ProjectSaveStatus.Success, (await session.Lifecycle.SaveProjectAsAsync(target)).Status);
        var after = (await session.Workspace.SnapshotEntriesAsync())!;
        Assert.False(activation.IsWorkspaceOpen(_project));
        Assert.True(activation.IsWorkspaceOpen(target));
        Assert.Equal(target, after.WorkspaceId);
        Assert.NotEqual(before.SessionId, after.SessionId);
        await session.Lifecycle.CloseProjectAsync();
    }

    [Fact]
    public async Task ValidationFindings_DoNotBlockSavingADraft()
    {
        var s = await OpenAsync();
        s.Store.NotifyValueChanged(Item(s, "en", "app.title"), "Draft {broken");
        _findings.Add(new ValidationResult("placeholder", ValidationSeverity.Error, "broken", "app.title", "en"));

        var result = await s.Lifecycle.SaveProjectAsync();

        Assert.Equal(ProjectSaveStatus.Success, result.Status);
        Assert.Single(result.Findings!);
        Assert.Contains("Draft {broken", Read("en.json"));
        Assert.False(s.Store.IsDirty);
    }

    [Fact]
    public async Task StrictPolicy_RefusesToSaveWhileErrorsExist()
    {
        var s = await OpenAsync();
        s.Store.NotifyValueChanged(Item(s, "en", "app.title"), "Changed");
        _findings.Add(new ValidationResult("r", ValidationSeverity.Error, "bad"));

        var result = await s.Lifecycle.SaveProjectAsync(new SaveOptions(EnforceValidation: true));

        Assert.Equal(ProjectSaveStatus.ValidationErrors, result.Status);
        Assert.Contains("Hello", Read("en.json"));
        Assert.True(s.Store.IsDirty);
    }

    [Fact]
    public async Task FailureInTheMiddleOfAMultiFileSave_RestoresEveryFileAndKeepsWorkUnsaved()
    {
        var s = await OpenAsync();
        var before = Read("en.json");
        s.Store.NotifyValueChanged(Item(s, "en", "app.title"), "New English");
        s.Store.NotifyValueChanged(Item(s, "de", "app.title"), "Neues Deutsch");
        // de.json becomes a directory: the English file is written first, then the German write fails.
        File.Delete(Path.Combine(_project, "de.json"));
        Directory.CreateDirectory(Path.Combine(_project, "de.json"));

        var result = await s.Lifecycle.SaveProjectAsync(new SaveOptions(OverwriteExternalChanges: true));

        Assert.Equal(ProjectSaveStatus.FileSystemError, result.Status);
        Assert.Contains("restored", result.ErrorMessage);
        Assert.Equal(before, Read("en.json"));
        Assert.True(s.Store.IsDirty);
        Assert.Equal("New English", Item(s, "en", "app.title").Value);
        Assert.Empty(Directory.EnumerateFiles(_project, ".*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task PermissionError_ReportsFailureAndKeepsWorkUnsaved()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses Unix file modes to make the folder read-only.");
        Assert.SkipWhen(Environment.UserName == "root", "root can write to a read-only folder.");
        var s = await OpenAsync();
        var before = Read("en.json");
        s.Store.NotifyValueChanged(Item(s, "en", "app.title"), "New");
        File.SetUnixFileMode(_project, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        var result = await s.Lifecycle.SaveProjectAsync();

        Assert.Equal(ProjectSaveStatus.FileSystemError, result.Status);
        Assert.True(s.Store.IsDirty);
        Assert.Equal(before, Read("en.json"));
    }

    [Fact]
    public async Task ExternalEditBeforeSave_IsNotOverwrittenUnlessConfirmed()
    {
        var s = await OpenAsync();
        s.Store.NotifyValueChanged(Item(s, "en", "app.title"), "Mine");
        File.WriteAllText(Path.Combine(_project, "en.json"), "{\n  \"app\": { \"title\": \"Theirs\", \"bye\": \"Bye\" }\n}\n");

        var blocked = await s.Lifecycle.SaveProjectAsync();

        Assert.Equal(ProjectSaveStatus.ExternalChanges, blocked.Status);
        Assert.Equal("en.json", Path.GetFileName(Assert.Single(blocked.ExternalFiles!)));
        Assert.Contains("Theirs", Read("en.json"));
        Assert.True(s.Store.IsDirty);

        var forced = await s.Lifecycle.SaveProjectAsync(new SaveOptions(OverwriteExternalChanges: true));

        Assert.Equal(ProjectSaveStatus.Success, forced.Status);
        Assert.Contains("Mine", Read("en.json"));
        Assert.Equal(ProjectSaveStatus.Success, (await s.Lifecycle.SaveProjectAsync()).Status);
    }

    [Fact]
    public async Task SaveProtectsResourceWhoseLanguageHasNoRowsOrConfiguredLanguage()
    {
        var settings = ProjectSettings.LoadFrom(_project)!;
        settings.Languages.Remove("de");
        settings.Save();
        const string emptyResource = "{\n}\n";
        File.WriteAllText(Path.Combine(_project, "de.json"), emptyResource);

        var s = await OpenAsync();
        var project = s.Lifecycle.CurrentProject!;
        Assert.Contains(project.ResourceDocuments, d => d.Resource.Language == "de" && d.Resource.RelativePath == "de.json");
        Assert.DoesNotContain("de", project.Languages);
        Assert.DoesNotContain(s.Store.Translations, t => t.Language == "de");
        s.Store.NotifyValueChanged(Item(s, "en", "app.title"), "Saved edit");

        var result = await s.Lifecycle.SaveProjectAsync();

        Assert.Equal(ProjectSaveStatus.Success, result.Status);
        Assert.Contains("Saved edit", Read("en.json"));
        Assert.False(s.Store.IsDirty);
        var previous = Path.Combine(SaveTransaction.RecoveryRoot(_project), "previous");
        Assert.Contains(Directory.GetFiles(previous, "*.bak"), file => File.ReadAllText(file) == emptyResource);
    }

    [Fact]
    public async Task SuccessfulSave_KeepsThePreviousVersionOfEachFile()
    {
        var s = await OpenAsync();
        var before = Read("en.json");
        s.Store.NotifyValueChanged(Item(s, "en", "app.title"), "New");

        Assert.Equal(ProjectSaveStatus.Success, (await s.Lifecycle.SaveProjectAsync()).Status);

        var previous = Path.Combine(SaveTransaction.RecoveryRoot(_project), "previous");
        Assert.Contains(Directory.GetFiles(previous, "*.bak"), f => File.ReadAllText(f) == before);
        Assert.False(Directory.Exists(Path.Combine(SaveTransaction.RecoveryRoot(_project), "pending")));
    }

    [Fact]
    public async Task InterruptedSave_IsOfferedForRestoreOnNextOpen()
    {
        var original = Read("de.json");
        // A save that died after starting: journal written, one file half-way changed, no commit.
        SaveTransaction.Begin(_project, [Path.Combine(_project, "de.json"), Path.Combine(_project, "fr.json")]);
        File.WriteAllText(Path.Combine(_project, "de.json"), "{ \"app\": ");
        File.WriteAllText(Path.Combine(_project, "fr.json"), "{}");

        var s = await OpenAsync();
        Assert.True(s.Lifecycle.HasInterruptedSave);

        var result = await s.Lifecycle.RestoreInterruptedSaveAsync();

        Assert.True(result.Complete);
        Assert.Equal(original, Read("de.json"));
        Assert.False(File.Exists(Path.Combine(_project, "fr.json")));
        Assert.False(s.Lifecycle.HasInterruptedSave);
    }

    [Fact]
    public async Task UnsavedEdits_SurviveACrashAndComeBackOnReopen()
    {
        var first = await OpenAsync();
        first.Store.NotifyValueChanged(Item(first, "en", "app.title"), "Edited before crash");
        first.Store.AddItems([new TranslationItem { Language = "en", Namespace = "app.fresh", Value = "Brand new" }]);
        first.Lifecycle.FlushRecoveryDraft();
        // "Crash": the first session is simply abandoned without saving or closing.

        var second = await OpenAsync();
        Assert.NotNull(second.Lifecycle.PendingRecovery);
        Assert.False(second.Store.IsDirty);

        var applied = second.Lifecycle.ApplyRecovery();

        Assert.Equal(2, applied.Applied);
        Assert.Empty(applied.Conflicts);
        Assert.Equal("Edited before crash", Item(second, "en", "app.title").Value);
        Assert.Equal("Brand new", Item(second, "en", "app.fresh").Value);
        Assert.True(second.Store.IsDirty);
        Assert.Contains("Hello", Read("en.json"));
    }

    [Fact]
    public async Task TypedLiteralRenameMetadataAndDocumentStateSurviveCrashRecovery()
    {
        File.WriteAllText(Path.Combine(_project, "en.json"), """{"a.b":"Literal","a":{"b":"Nested"}}""");
        var first = await OpenAsync();
        var literal = first.Store.Translations.Single(i => i.Language == "en" && i.Value == "Literal");
        var entryId = literal.Identity!.EntryId;
        literal.Namespace = "renamed";
        literal.IsApproved = true;
        first.Store.NotifyCommentChanged(literal, "Recovered note");
        first.Store.NotifyValueChanged(literal, "Recovered literal");
        first.Lifecycle.CurrentProject!.ResourceDocuments.Single(d => d.Resource.Language == "en").Data["opaque.test"] = System.Text.Json.JsonSerializer.SerializeToElement(42);
        first.Lifecycle.FlushRecoveryDraft();

        var second = await OpenAsync();
        Assert.NotNull(second.Lifecycle.PendingRecovery);
        Assert.Empty(second.Lifecycle.ApplyRecovery().Conflicts);
        var recovered = second.Store.Translations.Single(i => i.Value == "Recovered literal");
        Assert.Equal(entryId, recovered.Identity!.EntryId);
        Assert.Equal("renamed", recovered.Identity.Path.Single().Property);
        Assert.Equal("Recovered note", recovered.Comment);
        Assert.True(recovered.IsApproved);
        Assert.Equal(ProjectSaveStatus.Success, (await second.Lifecycle.SaveProjectAsync()).Status);
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(_project, "en.json")));
        Assert.Equal("Recovered literal", json.RootElement.GetProperty("renamed").GetString());
        Assert.Equal("Nested", json.RootElement.GetProperty("a").GetProperty("b").GetString());
        Assert.False(json.RootElement.TryGetProperty("a.b", out _));
        Assert.Equal(42, second.Lifecycle.CurrentProject!.ResourceDocuments.Single(d => d.Resource.Language == "en").Data["opaque.test"].GetInt32());
    }

    [Fact]
    public async Task Recovery_NeverReplacesNewerDiskContent()
    {
        var first = await OpenAsync();
        first.Store.NotifyValueChanged(Item(first, "en", "app.title"), "My edit");
        first.Store.NotifyValueChanged(Item(first, "en", "app.bye"), "My bye");
        first.Lifecycle.FlushRecoveryDraft();
        // The file is changed elsewhere (one of the two edited keys) before the project is reopened.
        File.WriteAllText(Path.Combine(_project, "en.json"), "{\n  \"app\": { \"title\": \"Changed on disk\", \"bye\": \"Bye\" }\n}\n");

        var second = await OpenAsync();
        var applied = second.Lifecycle.ApplyRecovery();

        Assert.Equal(1, applied.Applied);
        Assert.Equal("app.title", Assert.Single(applied.Conflicts).Namespace);
        Assert.Equal("Changed on disk", Item(second, "en", "app.title").Value);
        Assert.Equal("My bye", Item(second, "en", "app.bye").Value);
    }

    [Fact]
    public async Task DraftIsRemovedAfterASuccessfulSaveAndWhenEditsAreDiscarded()
    {
        var saved = await OpenAsync();
        saved.Store.NotifyValueChanged(Item(saved, "en", "app.title"), "Saved");
        saved.Lifecycle.FlushRecoveryDraft();
        Assert.NotNull(saved.Drafts.TryRead(_project));
        await saved.Lifecycle.SaveProjectAsync();
        Assert.Null(saved.Drafts.TryRead(_project));

        var discarded = await OpenAsync(UnsavedChangesChoice.Discard);
        discarded.Store.NotifyValueChanged(Item(discarded, "en", "app.title"), "Thrown away");
        discarded.Lifecycle.FlushRecoveryDraft();
        Assert.NotNull(discarded.Drafts.TryRead(_project));
        await discarded.Lifecycle.CloseProjectAsync();
        Assert.Null(discarded.Drafts.TryRead(_project));
    }

    [Fact]
    public async Task UndecidedRecoveryDraft_IsNotOverwrittenByTheTimer()
    {
        var first = await OpenAsync();
        first.Store.NotifyValueChanged(Item(first, "en", "app.title"), "Precious");
        first.Lifecycle.FlushRecoveryDraft();

        var second = await OpenAsync();
        second.Lifecycle.FlushRecoveryDraft(); // nothing dirty in this session: must not delete the old draft

        Assert.Equal("Precious", second.Drafts.TryRead(_project)!.Entries.Single().Value);
    }

    [Fact]
    public async Task Recovery_RestoresDeletedKeysAndApprovals()
    {
        var first = await OpenAsync();
        first.Store.RemoveItems(t => t.Namespace == "app.bye");
        Item(first, "de", "app.title").IsApproved = true;
        first.Lifecycle.FlushRecoveryDraft();

        var second = await OpenAsync();
        Assert.Equal(3, second.Lifecycle.PendingRecovery!.ChangeCount); // two deletions (en, de) and one approval
        var applied = second.Lifecycle.ApplyRecovery();

        Assert.Equal(3, applied.Applied);
        Assert.DoesNotContain(second.Store.Translations, t => t.Namespace == "app.bye");
        Assert.True(Item(second, "de", "app.title").IsApproved);
        Assert.Equal(ProjectSaveStatus.Success, (await second.Lifecycle.SaveProjectAsync()).Status);
        Assert.DoesNotContain("bye", Read("en.json"));
    }

    [Fact]
    public async Task Recovery_DoesNotDeleteAKeyThatChangedOnDisk()
    {
        var first = await OpenAsync();
        first.Store.RemoveItems(t => t.Language == "en" && t.Namespace == "app.bye");
        first.Lifecycle.FlushRecoveryDraft();
        File.WriteAllText(Path.Combine(_project, "en.json"), "{\n  \"app\": { \"title\": \"Hello\", \"bye\": \"Changed elsewhere\" }\n}\n");

        var second = await OpenAsync();
        var applied = second.Lifecycle.ApplyRecovery();

        Assert.Equal(0, applied.Applied);
        Assert.Equal("app.bye", Assert.Single(applied.Conflicts).Namespace);
        Assert.Equal("Changed elsewhere", Item(second, "en", "app.bye").Value);
    }

    [Fact]
    public async Task RollbackAlsoRemovesFilesTheSaveCreatedThatNobodyListed()
    {
        var transaction = SaveTransaction.Begin(_project, [Path.Combine(_project, "en.json")]);
        File.WriteAllText(Path.Combine(_project, "en.json"), "changed");
        File.WriteAllText(Path.Combine(_project, "it.json"), "{}"); // created by the save, never listed
        File.WriteAllText(Path.Combine(_project, "notes.txt"), "not a project file");

        var result = transaction.Rollback();

        Assert.True(result.Complete);
        Assert.False(File.Exists(Path.Combine(_project, "it.json")));
        Assert.True(File.Exists(Path.Combine(_project, "notes.txt")));
        Assert.Contains("Hello", Read("en.json"));
    }

    [Fact]
    public async Task ExternalMerge_KeepsLocalEditsUnsaved_AndTakesDiskChangesAsSaved()
    {
        var s = await OpenAsync(mergeExternalChanges: true);
        s.Store.NotifyValueChanged(Item(s, "en", "app.title"), "Mine");
        File.WriteAllText(Path.Combine(_project, "en.json"), "{\n  \"app\": { \"title\": \"Hello\", \"bye\": \"Bye from disk\" }\n}\n");

        s.Watcher.FilesChanged += Raise.Event();
        for (var i = 0; i < 50 && Item(s, "en", "app.bye").Value != "Bye from disk"; i++) await Task.Delay(50);

        Assert.Equal("Bye from disk", Item(s, "en", "app.bye").Value);
        Assert.Equal("Mine", Item(s, "en", "app.title").Value);
        Assert.Equal(["app.title"], s.Store.GetDirtyItems().Where(t => t.Language == "en").Select(t => t.Namespace));
        Assert.False((await s.Workspace.SnapshotAsync())!.Find("app.bye", "en")!.IsModified);

        // The merge acknowledged the disk change, so saving is allowed and writes both.
        Assert.Equal(ProjectSaveStatus.Success, (await s.Lifecycle.SaveProjectAsync()).Status);
        var saved = Read("en.json");
        Assert.Contains("Mine", saved);
        Assert.Contains("Bye from disk", saved);
        Assert.False(s.Store.IsDirty);
    }

    [Fact]
    public async Task ConfiguredSourceConnectionsActivateAfterWorkspacePublicationAndUnwindOnFailure()
    {
        var settings = ProjectSettings.LoadFrom(_project)!;
        settings.Sources = [new() { Id = "ok-conn", Plugin = "p2" }, new() { Id = "fail-conn", Plugin = "p3" }];
        settings.Save();

        var events = new List<string>();
        var workspaceProbe = new LifecycleProbe(async (_, _) =>
        {
            events.Add("workspace-active");
            await Task.CompletedTask;
        }, lifetime: PluginLifetime.Workspace);

        var okConnProbe = new LifecycleProbe(async (ctx, _) =>
        {
            if (ctx.ConnectionId != "ok-conn") return;
            events.Add("ok-conn-active");
            await Task.CompletedTask;
        }, async ctx =>
        {
            if (ctx.ConnectionId != "ok-conn") return;
            events.Add("ok-conn-disposed");
            await Task.CompletedTask;
        }, lifetime: PluginLifetime.Connection);

        var failConnProbe = new LifecycleProbe(async (ctx, _) =>
        {
            if (ctx.ConnectionId != "fail-conn") return;
            events.Add("fail-conn-failed");
            throw new InvalidOperationException("Remote host unreachable");
        }, async ctx =>
        {
            if (ctx.ConnectionId != "fail-conn") return;
            events.Add("fail-conn-unwound");
            await Task.CompletedTask;
        }, lifetime: PluginLifetime.Connection);

        await using var activation = new PluginActivationService([
            new("p1", "ws", workspaceProbe),
            new("p2", "ok", okConnProbe),
            new("p3", "fail", failConnProbe)]);

        var session = await OpenAsync(activation: activation);

        Assert.Contains("workspace-active", events);
        Assert.Contains("ok-conn-active", events);
        Assert.Contains("fail-conn-failed", events);
        Assert.True(session.Lifecycle.IsProjectOpen);
        Assert.Equal("Connected", session.Lifecycle.ConnectionStates["ok-conn"]);
        Assert.Contains("Remote host unreachable", session.Lifecycle.ConnectionStates["fail-conn"]);

        await session.Lifecycle.CloseProjectAsync();
        Assert.Contains("ok-conn-disposed", events);
    }

    [Fact]
    public async Task SourceConnectionReplacementPreservesWorkspaceScopeAndReconcilesDirtyEdits()
    {
        var settings = ProjectSettings.LoadFrom(_project)!;
        settings.Sources = [new() { Id = "conn-a", Plugin = "pc" }];
        settings.Save();

        var events = new List<string>();
        var workspaceProbe = new LifecycleProbe(async (_, _) =>
        {
            events.Add("workspace-activated");
            await Task.CompletedTask;
        }, async _ =>
        {
            events.Add("workspace-disposed");
            await Task.CompletedTask;
        }, lifetime: PluginLifetime.Workspace);

        var connAProbe = new LifecycleProbe(async (ctx, _) =>
        {
            if (ctx.ConnectionId != "conn-a") return;
            events.Add("conn-a-active");
            await Task.CompletedTask;
        }, async ctx =>
        {
            if (ctx.ConnectionId != "conn-a") return;
            events.Add("conn-a-disposed");
            await Task.CompletedTask;
        }, lifetime: PluginLifetime.Connection);

        var connBProbe = new LifecycleProbe(async (ctx, _) =>
        {
            if (ctx.ConnectionId != "conn-b") return;
            events.Add("conn-b-active");
            await Task.CompletedTask;
        }, async ctx =>
        {
            if (ctx.ConnectionId != "conn-b") return;
            events.Add("conn-b-disposed");
            await Task.CompletedTask;
        }, lifetime: PluginLifetime.Connection);

        await using var activation = new PluginActivationService([
            new("p1", "ws", workspaceProbe),
            new("pc", "conn-a", connAProbe),
            new("pc", "conn-b", connBProbe)]);

        var session = await OpenAsync(activation: activation);
        Assert.Contains("workspace-activated", events);
        Assert.Contains("conn-a-active", events);

        // Edit a value to make it dirty
        session.Store.NotifyValueChanged(Item(session, "en", "app.title"), "Reconciled Edit");
        Assert.True(session.Store.IsDirty);

        // Replace connection
        var replaced = await session.Lifecycle.ReplaceConnectionAsync("conn-a", "conn-b");
        Assert.True(replaced);

        Assert.Contains("conn-a-disposed", events);
        Assert.Contains("conn-b-active", events);
        Assert.DoesNotContain("workspace-disposed", events); // Workspace scope was NOT closed!
        Assert.Equal("Connected", session.Lifecycle.ConnectionStates["conn-b"]);
        Assert.False(session.Lifecycle.ConnectionStates.ContainsKey("conn-a"));

        // Verify dirty edit survived and was reconciled in workspace
        var snapshot = await session.Workspace.SnapshotAsync();
        Assert.Equal("Reconciled Edit", snapshot!.Find("app.title", "en")!.Value);

        await session.Lifecycle.CloseProjectAsync();
        Assert.Contains("conn-b-disposed", events);
        Assert.Contains("workspace-disposed", events);
    }

    [Fact]
    public async Task HostShutdownOrderingDisposesConnectionsThenWorkspaceThenApplication()
    {
        var settings = ProjectSettings.LoadFrom(_project)!;
        settings.Sources = [new() { Id = "conn", Plugin = "p3" }];
        settings.Save();

        var teardownOrder = new List<string>();

        var appProbe = new LifecycleProbe(async (_, _) => await Task.CompletedTask,
            async _ => { teardownOrder.Add("app"); await Task.CompletedTask; }, lifetime: PluginLifetime.Application);

        var wsProbe = new LifecycleProbe(async (_, _) => await Task.CompletedTask,
            async _ => { teardownOrder.Add("workspace"); await Task.CompletedTask; }, lifetime: PluginLifetime.Workspace);

        var connProbe = new LifecycleProbe(async (_, _) => await Task.CompletedTask,
            async _ => { teardownOrder.Add("connection"); await Task.CompletedTask; }, lifetime: PluginLifetime.Connection);

        await using var activation = new PluginActivationService([
            new("p1", "app", appProbe),
            new("p2", "ws", wsProbe),
            new("p3", "conn", connProbe)]);

        await activation.ActivateApplicationAsync();
        var session = await OpenAsync(activation: activation);

        // Host shutdown: dispose lifecycle service, then activation service
        await session.Lifecycle.DisposeAsync();
        await activation.DisposeAsync();

        Assert.Equal(["connection", "workspace", "app"], teardownOrder);
    }

    [Fact]
    public async Task OverlappingProjectOpensSerializeCleanlyWithoutLeakingSessions()
    {
        var otherProject = Path.Combine(_root, "project2");
        Directory.CreateDirectory(otherProject);
        new ProjectService(new FileService(NullLogger<FileService>.Instance), FormatTestHost.SaveStrategies, FormatTestHost.Factory,
                new ProjectModeResolver(), NullLogger<ProjectService>.Instance)
            .CreateProject(otherProject, ["en"], FormatIds.Json);
        File.WriteAllText(Path.Combine(otherProject, "en.json"), "{\"app\":{\"title\":\"P2\"}}\n");

        var wsOpens = new List<string>();
        var wsCloses = new List<string>();

        var probe = new LifecycleProbe(async (ctx, _) =>
        {
            wsOpens.Add(ctx.WorkspaceId!);
            await Task.CompletedTask;
        }, async ctx =>
        {
            wsCloses.Add(ctx.WorkspaceId!);
            await Task.CompletedTask;
        }, lifetime: PluginLifetime.Workspace);

        await using var activation = new PluginActivationService([new("p1", "ws", probe)]);

        var store = new TranslationManagementService(Substitute.For<IUndoRedoService>());
        var projects = new ProjectService(new FileService(NullLogger<FileService>.Instance), FormatTestHost.SaveStrategies, FormatTestHost.Factory,
            new ProjectModeResolver(), NullLogger<ProjectService>.Instance);
        var watcher = Substitute.For<IFileWatcherService>();
        var validation = Substitute.For<IValidationPipeline>();
        validation.RunAll(Arg.Any<ValidationContext>()).Returns(_ => _findings.ToList());
        var unsaved = Substitute.For<IUnsavedChangesHandler>();
        unsaved.PromptAsync().Returns(_ => Task.FromResult(UnsavedChangesChoice.Save));
        var drafts = new RecoveryDraftService(_drafts);
        var external = Substitute.For<IExternalChangeHandler>();
        var workspace = new WorkspaceService(store, validation);
        var lifecycle = new ProjectLifecycleService(projects, store, watcher, validation, Substitute.For<IAutoSaveService>(),
            Substitute.For<IDiffMergeEngine>(), Substitute.For<IAuditService>(), Substitute.For<IRecentProjectService>(),
            new CommentPersistenceService(NullLogger<CommentPersistenceService>.Instance, FormatTestHost.Factory),
            new LanguageManagementService(store, projects, watcher, NullLogger<LanguageManagementService>.Instance),
            unsaved, external, NullLogger<ProjectLifecycleService>.Instance, drafts, activation, workspace);

        // Run two overlapping opens
        var open1 = lifecycle.OpenProjectAsync(_project);
        var open2 = lifecycle.OpenProjectAsync(otherProject);

        var results = await Task.WhenAll(open1, open2);

        Assert.Equal(ProjectOpenStatus.Success, results[0].Status);
        Assert.Equal(ProjectOpenStatus.Success, results[1].Status);
        Assert.Equal(otherProject, lifecycle.CurrentProject!.ProjectPath);

        // Verify the first project was closed when second opened
        Assert.Contains(_project, wsOpens);
        Assert.Contains(_project, wsCloses);
        Assert.Contains(otherProject, wsOpens);
        Assert.DoesNotContain(otherProject, wsCloses);

        await lifecycle.CloseProjectAsync();
        Assert.Contains(otherProject, wsCloses);
    }

    [Fact]
    public async Task SourceSessionSwitchingResolvesPendingEditsAndRejectsLateOldSessionEvents()
    {
        var otherProject = Path.Combine(_root, "project-switch");
        Directory.CreateDirectory(otherProject);
        new ProjectService(new FileService(NullLogger<FileService>.Instance), FormatTestHost.SaveStrategies, FormatTestHost.Factory,
                new ProjectModeResolver(), NullLogger<ProjectService>.Instance)
            .CreateProject(otherProject, ["en"], FormatIds.Json);
        File.WriteAllText(Path.Combine(otherProject, "en.json"), "{\"app\":{\"title\":\"P2\"}}\n");

        await using var activation = new PluginActivationService([]);
        var session = await OpenAsync(onClose: UnsavedChangesChoice.Save, activation: activation);
        var oldSessionId = session.Workspace.SessionId;

        // Subscribe to old session
        var subscription = (await session.Workspace.SubscribeAsync())!;
        var receivedChanges = new List<WorkspaceChangeKind>();
        var subscriptionTask = Task.Run(async () =>
        {
            await foreach (var change in subscription.Changes)
            {
                receivedChanges.Add(change.Kind);
            }
        });

        // Edit pending in projection
        session.Store.NotifyValueChanged(Item(session, "en", "app.title"), "Pending Before Switch");
        Assert.True(session.Store.IsDirty);

        // Switch to other project
        var switchResult = await session.Lifecycle.OpenProjectAsync(otherProject);
        Assert.Equal(ProjectOpenStatus.Success, switchResult.Status);
        Assert.Equal(otherProject, session.Lifecycle.CurrentProject!.ProjectPath);

        // Verify pending edit was saved to project 1 on disk
        Assert.Contains("Pending Before Switch", Read("en.json"));

        // Verify old subscription completed with Closed event
        await subscriptionTask;
        Assert.Contains(WorkspaceChangeKind.Closed, receivedChanges);

        // Verify new session has a different session ID
        var newSessionId = session.Workspace.SessionId;
        Assert.NotEqual(oldSessionId, newSessionId);

        // Verify late edit using old session ID is rejected
        var lateResult = await session.Workspace.ApplyEntriesAsync("late-plugin",
            new(oldSessionId, 0, [new SetEntryValue(Guid.NewGuid(), "en", "Late")]));
        Assert.False(lateResult.Applied);
        Assert.Equal(EditIssueKind.Stale, lateResult.Issues.Single().Kind);

        await session.Lifecycle.CloseProjectAsync();
    }
}
