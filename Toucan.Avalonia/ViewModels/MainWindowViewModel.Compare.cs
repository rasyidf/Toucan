using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toucan.Avalonia.Locales;
using Toucan.Core.Models;
using Toucan.Core.Services;

namespace Toucan.Avalonia.ViewModels;

/// <summary>
/// Compare: another folder with the same keys (a release, a branch, a vendor's pack) shown read-only beside the open project,
/// one card per key in a split pane, with its text taken one translation at a time or reviewed in bulk. The link and the
/// language pairing are kept in the project file and the comparison reopens with the project.
/// </summary>
public partial class MainWindowViewModel
{
    /// <summary>The compared project while one is open beside this one; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsComparing))]
    private CompareViewModel? compare;

    /// <summary>A project is compared: the editor shows the compared side of every card.</summary>
    public bool IsComparing => Compare is not null;

    /// <summary>Why the saved comparison could not be opened; empty when it opened or none is saved.</summary>
    [ObservableProperty] private string compareProblem = string.Empty;

    /// <summary>The comparison being restored after the project opened (tests wait for it).</summary>
    internal Task CompareRestore { get; private set; } = Task.CompletedTask;

    partial void OnCompareChanged(CompareViewModel? value) => AttachCompare();

    /// <summary>Project → Compare with Folder…: chooses a folder, compares with it, and remembers it in the project.</summary>
    [RelayCommand]
    private async Task CompareWithFolder()
    {
        if (ProjectSettings is not { } settings) return;
        var folder = await _dialogService.SelectFolderAsync(Compare?.Folder ?? Path.GetDirectoryName(CurrentPath), Loc.T("Compare with Folder"));
        if (folder is null) return;
        await StartCompareAsync(settings, folder, new Dictionary<string, string>(StringComparer.Ordinal), remember: true);
    }

    /// <summary>Stops comparing and forgets the compared folder.</summary>
    [RelayCommand]
    private void CloseCompare()
    {
        Compare = null;
        CompareProblem = string.Empty;
        if (ProjectSettings is { Compare: not null } settings)
        {
            settings.Compare = null;
            SaveCompareLink(settings);
        }
        StatusText = Loc.T("Stopped comparing");
    }

    /// <summary>Reads the compared folder again, after it changed on disk.</summary>
    [RelayCommand]
    private Task ReloadCompare() => ProjectSettings is { Compare: { } link } settings
        ? StartCompareAsync(settings, link.FullFolder(settings.ProjectPath), link.Languages, remember: false)
        : Task.CompletedTask;

    /// <summary>Reviews everything the compared project has that this one lacks or has differently, and takes what is included.</summary>
    [RelayCommand]
    private async Task SyncFromCompare()
    {
        if (Compare is not { } compare) return;
        FlushPendingEdits();
        var rows = ProjectComparison.Compare(AllTranslation, compare.Project, compare.Map);
        var vm = new CompareSyncViewModel(compare.Name, rows, compare.Map);
        if (!vm.HasRows)
        {
            await _messageService.ShowMessageAsync(Loc.Format("This project already has everything {0} has.", compare.Name), Loc.T("Sync from Compared"));
            return;
        }
        if (!await _dialogService.ShowCompareSyncAsync(vm)) return;
        await TakeComparedAsync(vm.Selected);
    }

    /// <summary>Shows the keys only the compared project has instead of this project's cards, or goes back.</summary>
    [RelayCommand]
    private void ToggleOnlyInCompared()
    {
        if (Compare is { } compare) compare.ShowOnlyInCompared = !compare.ShowOnlyInCompared && compare.HasOnlyInCompared;
    }

    /// <summary>
    /// Takes the compared text for <paramref name="rows"/>: adds the languages only the compared project has, then applies
    /// the rest as one undoable edit of this project.
    /// </summary>
    internal async Task TakeComparedAsync(IReadOnlyList<CompareRow> rows)
    {
        if (Compare is not { } compare || rows.Count == 0) return;
        FlushPendingEdits();
        var added = rows.Where(r => !ProjectLanguages().Contains(r.Language, StringComparer.Ordinal)).Select(r => r.Language).Distinct(StringComparer.Ordinal).ToList();
        foreach (var language in added)
        {
            await AddLanguageAsync(language);
            if (ProjectLanguages().Contains(language, StringComparer.Ordinal)) continue;
            // AddLanguageAsync says why when it refuses; say also that nothing was taken.
            await _messageService.ShowMessageAsync(
                Loc.Format("Could not add {0}, so nothing was taken from {1}. Languages added before it stay in the project.", language, compare.Name),
                Loc.T("Compare"));
            return;
        }
        if (added.Count > 0 && ProjectSettings is { } settings)
        {
            // A language taken from the compared project stays paired with it.
            var map = new Dictionary<string, string>(compare.Map, StringComparer.Ordinal);
            foreach (var language in added) map[language] = language;
            Remember(settings, compare.Folder, map);
            Compare = CreateCompare(compare.Project, map);
        }
        if (ProjectComparison.TakeCompared(rows, Loc.Format("Took text from {0}", compare.Name)) is not { } edit) return;
        var result = ApplyWorkspaceEdit("compare", edit);
        if (!result.Applied)
        {
            await _messageService.ShowMessageAsync(result.Issues.FirstOrDefault()?.Message ?? Loc.T("The compared text could not be taken."), Loc.T("Compare"));
            return;
        }
        AttachCompare();
    }

    /// <summary>After the project opened: reopens the comparison its file remembers.</summary>
    private void RestoreCompare()
    {
        Compare = null;
        CompareProblem = string.Empty;
        if (ProjectSettings is not { Compare: { } link } settings) return;
        CompareRestore = StartCompareAsync(settings, link.FullFolder(settings.ProjectPath), link.Languages, remember: false);
    }

    private async Task StartCompareAsync(ProjectSettings settings, string folder, IReadOnlyDictionary<string, string> saved, bool remember)
    {
        ComparedProject project;
        try
        {
            var projectPath = settings.ProjectPath;
            project = await Task.Run(() => ProjectComparison.Load(_projectService, folder, projectPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException
            or System.Text.Json.JsonException or System.Xml.XmlException or NotSupportedException)
        {
            CompareProblem = Loc.Format("Could not compare with {0}: {1}", folder, ex.Message);
            if (remember) await _messageService.ShowMessageAsync(CompareProblem, Loc.T("Compare"));
            return;
        }
        // The project may have closed or changed while the folder was read.
        if (!ReferenceEquals(ProjectSettings, settings)) return;
        var map = ProjectComparison.LanguageMap(ProjectLanguages(), project.Languages, saved);
        if (map.Count == 0)
        {
            CompareProblem = Loc.Format("{0} has none of this project's languages ({1}). Pair them under Languages.", project.Name, string.Join(", ", project.Languages));
            if (remember) await _messageService.ShowMessageAsync(CompareProblem, Loc.T("Compare"));
        }
        else CompareProblem = string.Empty;
        Compare = CreateCompare(project, map);
        StatusText = Loc.Format("Comparing with {0}", project.Name);
        // After the status, so a failure to remember the link replaces it.
        if (remember) Remember(settings, folder, map);
    }

    private CompareViewModel CreateCompare(ComparedProject project, IReadOnlyDictionary<string, string> map) =>
        new(project, map, ProjectLanguages(), TakeComparedAsync, changed =>
        {
            if (ProjectSettings is not { } settings || Compare is not { } current) return;
            Remember(settings, current.Folder, changed);
            Compare = CreateCompare(current.Project, changed);
        });

    private void Remember(ProjectSettings settings, string folder, IReadOnlyDictionary<string, string> map)
    {
        // Only pairings that differ from the same code are worth keeping.
        settings.Compare = new CompareSettings
        {
            Folder = CompareSettings.StoredFolder(settings.ProjectPath, folder),
            Languages = map.Where(p => p.Key != p.Value).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
        };
        SaveCompareLink(settings);
    }

    /// <summary>
    /// Writes the compare link to toucan.tproj on its own (APP-09): other unsaved project settings are not saved with it,
    /// and a folder without a project file does not get one. A write error is reported, not thrown.
    /// </summary>
    private void SaveCompareLink(ProjectSettings settings)
    {
        try
        {
            settings.SaveCompareLink();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Services.AppLogging.Warn("Toucan.Compare", $"Could not save the compare link to {settings.ProjectPath}: {ex.Message}");
            StatusText = Loc.Format("The comparison works, but could not be remembered in the project file: {0}", ex.Message);
        }
    }

    /// <summary>Gives every shown card its compared side (or takes it away), and recounts the differences.</summary>
    private void AttachCompare()
    {
        foreach (var group in PagingController.PageData) group.Compared = Compare?.ForGroup(group);
        Compare?.Refresh(AllTranslation);
    }
}
