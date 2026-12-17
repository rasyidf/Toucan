using Toucan.Core.Models;

namespace Toucan.Core.Contracts.Services;

public interface IProjectService
{
    /// <summary>Load a project: reads toucan.project manifest + translations from folder.</summary>
    /// <remarks>Scans the folder on the calling thread; pass <paramref name="ct"/> to abort (throws <see cref="OperationCanceledException"/>).</remarks>
    /// <summary>Works out the framework and format from the files in <paramref name="folder"/> and sets them, with the languages found, on <paramref name="settings"/>.</summary>
    void DetectFramework(ProjectSettings settings, string folder) { }

    ProjectLoadResult LoadProject(string folder, IProgress<ScanProgress>? progress = null, CancellationToken ct = default);

    /// <summary>Create a new project with manifest and language files.</summary>
    ProjectSettings CreateProject(string folder, IEnumerable<string> languages, string formatId = FormatIds.Json, bool createManifest = true, string? name = null);

    /// <summary>Save translations using the project's configured style.</summary>
    void Save(ProjectSettings project, List<NsTreeItem> items, IEnumerable<TranslationItem> translations);

    internal void SavePlannedResources(ProjectSettings project, IReadOnlyCollection<TranslationItem> translations,
        IReadOnlyList<(ResourceDocumentState Document, string Path)> resources) => Save(project, [], translations);

    /// <summary>Add a new language file to an existing project.</summary>
    void CreateLanguage(string folder, string language, string formatId = FormatIds.Json);

    /// <summary>Relative path of a language's translation file: the project's custom path if set, else the format's default.</summary>
    string GetDefaultFilePath(ProjectSettings settings, string language);

    /// <summary>Absolute paths of all files currently holding a language's data (custom path first if configured).</summary>
    IReadOnlyList<string> GetLanguageFiles(ProjectSettings settings, string language);

    // Legacy overload kept for backward compat
    List<TranslationItem> Load(string folder);
    void Save(string path, string formatId, List<NsTreeItem> items, IEnumerable<TranslationItem> translations);
}

/// <summary>Result of loading a project — contains both settings and translations.</summary>
public class ProjectLoadResult
{
    public WorkspaceSource? Source { get; init; }
    public required ProjectSettings Settings { get; init; }
    public required List<TranslationItem> Translations { get; init; }

    /// <summary>Format limitations the user should know about before editing (empty when none).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
