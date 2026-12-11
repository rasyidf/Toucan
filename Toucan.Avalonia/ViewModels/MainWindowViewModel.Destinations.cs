using Toucan.Avalonia.Services;
using Toucan.Core.Models;

namespace Toucan.Avalonia.ViewModels;

/// <summary>
/// Document projects: structural edits choose a destination family (the same document across languages) before they enter the
/// workspace. The user is asked only when more than one family fits; the framework describes every new document path.
/// </summary>
public partial class MainWindowViewModel
{
    private IReadOnlyList<WorkspaceDestinationFamily> DestinationFamilies(params string[] languages) =>
        Workspace.Source is { } source && _documentRouter is not null
            ? _documentRouter.DestinationFamilies(source, ProjectLanguages().Concat(languages).Distinct(StringComparer.Ordinal))
            : [];

    private static string FamilyLabel(WorkspaceDestinationFamily family) =>
        $"{family.Label} ({string.Join(", ", family.ExistingDocuments.Order(StringComparer.Ordinal))})";

    /// <summary>Families whose namespace prefixes <paramref name="segments"/>, longest first; root families when none do.</summary>
    private async Task<(WorkspaceDestinationFamily Family, TranslationPath KeyPath)?> ChooseDestinationAsync(IReadOnlyList<string> segments, string title)
    {
        var families = DestinationFamilies();
        var matching = families.Where(f => f.Namespace.Segments.Count > 0 && f.Namespace.Segments.Count < segments.Count
            && f.Namespace.Segments.SequenceEqual(segments.Take(f.Namespace.Segments.Count), StringComparer.Ordinal)).ToList();
        if (matching.Count > 0)
        {
            var longest = matching.Max(f => f.Namespace.Segments.Count);
            matching = matching.Where(f => f.Namespace.Segments.Count == longest).ToList();
        }
        else matching = families.Where(f => f.Namespace.Segments.Count == 0).ToList();
        if (matching.Count == 0)
        {
            // Every document holds a namespace (common.json, auth.json) and the key names none of them: ask which one.
            var namespaced = families.Where(f => f.Namespace.Segments.Count > 0)
                .GroupBy(f => string.Join('.', f.Namespace.Segments), StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
            if (namespaced.Count == 0)
            {
                await _messageService.ShowMessageAsync("No source document can hold this key.", title);
                return null;
            }
            var names = namespaced.Select(g => g.Key).ToList();
            var name = await _dialogService.ShowPickAsync(title,
                $"This project keeps keys in namespace files. Choose the namespace for '{string.Join('.', segments)}'.", names, names[0]);
            if (name is null) return null;
            matching = namespaced[names.IndexOf(name)].ToList();
            segments = [.. matching[0].Namespace.Segments, .. segments];
        }
        var family = matching[0];
        if (matching.Count > 1)
        {
            var labels = matching.Select(FamilyLabel).ToList();
            var picked = await _dialogService.ShowPickAsync(title, "More than one source document can hold this key. Choose where to save it.", labels, labels[0]);
            if (picked is null) return null;
            family = matching[labels.IndexOf(picked)];
        }
        return (family, KeyPathIn(family, segments.Skip(family.Namespace.Segments.Count).ToList()));
    }

    /// <summary>
    /// A new key's path in <paramref name="family"/>'s documents: one dotted name (<c>"home.title"</c>) where they keep
    /// keys flat, by the key layout setting or, when it is Inherit, by the keys already in the file; nested segments otherwise.
    /// </summary>
    private TranslationPath KeyPathIn(WorkspaceDestinationFamily family, IReadOnlyList<string> segments)
    {
        if (segments.Count < 2) return new TranslationPath(segments.ToArray());
        var documents = Workspace.Source?.Documents.Where(d => family.Documents.Values.Contains(d.RelativePath, StringComparer.Ordinal)).ToList() ?? [];
        var configured = documents.Select(d => ProjectSettings?.ResourceDocuments.FirstOrDefault(r => r.Resource.RelativePath == d.RelativePath)?.Resource.Options.Layout)
            .FirstOrDefault(l => l is not null) ?? ProjectSettings?.ResourceOptions.Layout;
        // Only JSON content answers; other formats give no layout and keep nested segments.
        var layout = configured ?? documents.Select(d => Core.Services.ResourceJsonCodec.DetectLayout(d.Content)).FirstOrDefault(l => l is not null);
        return layout is ResourceLayout.Literal or ResourceLayout.Dotted ? new TranslationPath([string.Join('.', segments)]) : new TranslationPath(segments.ToArray());
    }

    private async Task CreateDocumentEntryAsync(string key)
    {
        FlushPendingEdits();
        if (await ChooseDestinationAsync(key.Split('.'), "New Key") is not { } choice) return;
        var result = Workspace.AddDocumentEntry(choice.Family, choice.KeyPath);
        if (!result.Applied) { await _messageService.ShowMessageAsync(result.Issues[0].Message, "New Key"); return; }
        // The chosen namespace may have been added in front of what was typed.
        key = string.Join('.', choice.Family.Namespace.Segments.Concat(choice.KeyPath.Segments));
        RefreshWorkspaceProjection(true, $"Added key {key}", result.ChangedUnits);
        RevealKey(key);
    }

    private void DuplicateDocumentEntry(Guid id)
    {
        var snapshot = Workspace.SnapshotEntriesAsync().GetAwaiter().GetResult()!;
        var units = snapshot.Units.Where(u => u.EntryId == id).ToList();
        if (units.Count == 0 || Workspace.FamilyOf(id, DestinationFamilies()) is not { } family)
        {
            StatusText = "The entry's source document cannot be determined.";
            return;
        }
        var path = units[0].KeyPath.Segments;
        var taken = snapshot.Units.Where(u => u.Namespace.Equals(family.Namespace)).Select(u => u.KeyPath).ToHashSet();
        TranslationPath copy;
        var n = 1;
        do copy = new(path.SkipLast(1).Append(path[^1] + (n++ == 1 ? "_copy" : $"_copy{n - 1}")).ToArray());
        while (taken.Contains(copy));
        var result = Workspace.AddDocumentEntry(family, copy, units.ToDictionary(u => u.Language, u => u.Value, StringComparer.Ordinal));
        if (!result.Applied) { StatusText = result.Issues[0].Message; return; }
        var key = string.Join('.', family.Namespace.Segments.Concat(copy.Segments));
        RefreshWorkspaceProjection(true, $"Duplicated key {key}", result.ChangedUnits);
        RevealKey(key);
    }

    /// <returns>An error message, or null when the language was added.</returns>
    private string? AddDocumentLanguage(string code)
    {
        FlushPendingEdits();
        var result = Workspace.AddDocumentLanguage(code, DestinationFamilies(code));
        if (!result.Applied) return result.Issues[0].Message;
        if (ProjectSettings is { } settings && !settings.Languages.Contains(code, StringComparer.Ordinal)) settings.Languages.Add(code);
        return result.Issues.Count > 0 ? result.Issues[0].Message : null;
    }

    private string? RemoveDocumentLanguage(string code)
    {
        FlushPendingEdits();
        var result = Workspace.RemoveDocumentLanguage(code);
        if (!result.Applied) return result.Issues[0].Message;
        ProjectSettings?.Languages.RemoveAll(l => string.Equals(l, code, StringComparison.Ordinal));
        return null;
    }

    /// <summary>The workspace already changed; refresh the projection and language-dependent presentation.</summary>
    private void AfterDocumentLanguagesChanged(string status)
    {
        RefreshWorkspaceProjection(true, status);
        if (StatusBarService.Instance.ViewModel is { } sb)
        {
            sb.AvailableLanguages.Clear();
            foreach (var lang in OrderedLanguages()) sb.AvailableLanguages.Add(lang);
        }
        InitLanguageVisibilityFilter(OrderedLanguages());
        StatusText = status;
    }
}
