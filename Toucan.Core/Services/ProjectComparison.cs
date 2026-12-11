using System.IO;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Models;
using Toucan.Plugins;

namespace Toucan.Core.Services;

/// <summary>How one translation of the open project compares with the compared project's.</summary>
public enum CompareStatus
{
    /// <summary>Both have the same text.</summary>
    Same,
    /// <summary>Both have text, and it differs.</summary>
    Different,
    /// <summary>The key is in both, untranslated here and translated there.</summary>
    EmptyInMain,
    /// <summary>The key is in both, translated here and untranslated there.</summary>
    EmptyInCompared,
    /// <summary>Only the compared project has the key (or the language).</summary>
    MissingInMain,
    /// <summary>Only the open project has the key.</summary>
    MissingInCompared,
}

/// <summary>
/// One translation compared: <paramref name="Language"/> is the open project's language (or, for a language only the compared
/// project has, its code), <paramref name="ComparedLanguage"/> the compared project's. A value is null where that side has no
/// such key or language. A language of the open project that is compared with none is not compared at all.
/// </summary>
public sealed record CompareRow(string Key, string Language, string ComparedLanguage, string? Value, string? ComparedValue, CompareStatus Status)
{
    /// <summary>The open project has the key, in some language at least.</summary>
    public bool KeyInMain { get; init; } = Value is not null;

    /// <summary>Taking the compared text changes the open project.</summary>
    public bool CanTake => Status is CompareStatus.Different or CompareStatus.EmptyInMain or CompareStatus.MissingInMain;
}

/// <summary>A project loaded read-only for comparison: never the open project, never saved.</summary>
public sealed class ComparedProject
{
    private readonly Dictionary<(string Key, string Language), TranslationItem> _index;

    public ComparedProject(string folder, string name, IReadOnlyList<string> languages, IReadOnlyList<TranslationItem> translations)
    {
        Folder = folder;
        Name = name;
        Languages = languages;
        Translations = translations;
        _index = new();
        foreach (var item in translations) _index.TryAdd((item.Namespace, item.Language), item);
        Keys = translations.Select(t => t.Namespace).Where(k => k.Length > 0).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The full path of the compared folder.</summary>
    public string Folder { get; }

    /// <summary>The compared project's name, for labels.</summary>
    public string Name { get; }

    /// <summary>The compared project's languages, as its files name them.</summary>
    public IReadOnlyList<string> Languages { get; }

    /// <summary>Its translations, all read-only.</summary>
    public IReadOnlyList<TranslationItem> Translations { get; }

    /// <summary>Every key the compared project has.</summary>
    public IReadOnlySet<string> Keys { get; }

    /// <summary>The compared translation of <paramref name="key"/> in the compared project's <paramref name="language"/>, or null.</summary>
    public TranslationItem? Find(string key, string language) => _index.GetValueOrDefault((key, language));
}

/// <summary>
/// Compares the open project with another project that has the same keys, and turns the differences the user takes into
/// one edit of the open project. The compared project is only read.
/// </summary>
public static class ProjectComparison
{
    /// <summary>The permissions every compared translation has: the compared project is never edited.</summary>
    public static readonly ResourcePermissions ReadOnly = new(false, false, false, "This is the compared project. Edit the open project, or take its text.");

    /// <summary>
    /// Loads <paramref name="folder"/> as a compared project, read-only. Throws <see cref="InvalidOperationException"/>
    /// when it is the open project's own folder or holds no translations.
    /// </summary>
    public static ComparedProject Load(IProjectService projects, string folder, string projectPath, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(projects);
        var full = Path.GetFullPath(folder);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException($"The compared folder was not found: {full}");
        var comparer = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (string.Equals(full.TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(projectPath).TrimEnd(Path.DirectorySeparatorChar), comparer))
            throw new InvalidOperationException("Choose another folder: this is the open project.");
        var loaded = projects.LoadProject(full, null, ct);
        var items = loaded.Translations.Where(t => t.Namespace.Length > 0).ToList();
        if (items.Count == 0) throw new InvalidOperationException($"No translations were found in {full}.");
        foreach (var item in items) item.Permissions = ReadOnly;
        var languages = items.Select(t => t.Language).Concat(loaded.Settings.Languages).Where(l => l.Length > 0)
            .Where(l => items.Any(t => t.Language == l)).Distinct(StringComparer.Ordinal).ToList();
        var name = string.IsNullOrWhiteSpace(loaded.Settings.Name) ? Path.GetFileName(full.TrimEnd(Path.DirectorySeparatorChar)) : loaded.Settings.Name!;
        return new ComparedProject(full, name, languages, items);
    }

    /// <summary>
    /// The compared language for each of <paramref name="languages"/>: the saved choice, else the same code, else the only
    /// compared language with the same base language (<c>en</c> and <c>en-US</c>). A language with no counterpart is left out.
    /// </summary>
    public static Dictionary<string, string> LanguageMap(IEnumerable<string> languages, IReadOnlyList<string> comparedLanguages,
        IReadOnlyDictionary<string, string>? saved = null)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var main = languages.Distinct(StringComparer.Ordinal).ToList();
        foreach (var language in main)
        {
            if (saved?.GetValueOrDefault(language) is { } chosen && comparedLanguages.Contains(chosen, StringComparer.Ordinal))
                map[language] = chosen;
            else if (comparedLanguages.FirstOrDefault(c => string.Equals(c, language, StringComparison.OrdinalIgnoreCase)) is { } same)
                map[language] = same;
        }
        foreach (var language in main.Where(l => !map.ContainsKey(l)))
        {
            var root = BaseLanguage(language);
            var candidates = comparedLanguages.Where(c => BaseLanguage(c) == root && !map.ContainsValue(c)).ToList();
            if (candidates.Count == 1 && main.Count(l => BaseLanguage(l) == root) == 1) map[language] = candidates[0];
        }
        return map;
    }

    /// <summary>
    /// Every translation of both projects, matched by key and language through <paramref name="map"/>. Languages only the
    /// compared project has come last, as <see cref="CompareStatus.MissingInMain"/> under their own code.
    /// </summary>
    /// <param name="keys">Only these keys (one card's), or every key of both projects when null.</param>
    public static IReadOnlyList<CompareRow> Compare(IEnumerable<TranslationItem> translations, ComparedProject compared, IReadOnlyDictionary<string, string> map,
        IReadOnlyCollection<string>? keys = null)
    {
        ArgumentNullException.ThrowIfNull(compared);
        var only = keys?.ToHashSet(StringComparer.Ordinal);
        var main = translations.Where(t => t.Namespace.Length > 0 && only?.Contains(t.Namespace) != false).ToList();
        var mainKeys = main.Select(t => t.Namespace).ToHashSet(StringComparer.Ordinal);
        var mainLanguages = main.Select(t => t.Language).Concat(map.Keys).Distinct(StringComparer.Ordinal).ToList();
        var index = main.GroupBy(t => (t.Namespace, t.Language)).ToDictionary(g => g.Key, g => g.First());
        var allKeys = mainKeys.Concat(only is null ? compared.Keys : compared.Keys.Where(only.Contains)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var mapped = map.Values.ToHashSet(StringComparer.Ordinal);
        var extra = compared.Languages.Where(l => !mapped.Contains(l) && !mainLanguages.Contains(l, StringComparer.Ordinal)).ToList();

        var rows = new List<CompareRow>();
        foreach (var key in allKeys)
        {
            var inMain = mainKeys.Contains(key);
            var inCompared = compared.Keys.Contains(key);
            foreach (var language in mainLanguages)
            {
                var value = inMain ? index.GetValueOrDefault((key, language))?.Value ?? string.Empty : null;
                if (map.GetValueOrDefault(language) is not { } comparedLanguage) continue;
                var comparedValue = inCompared ? compared.Find(key, comparedLanguage)?.Value ?? string.Empty : null;
                rows.Add(new(key, language, comparedLanguage, value, comparedValue, Status(value, comparedValue)) { KeyInMain = inMain });
            }
            foreach (var language in extra)
            {
                var comparedValue = inCompared ? compared.Find(key, language)?.Value ?? string.Empty : null;
                if (string.IsNullOrEmpty(comparedValue)) continue;
                rows.Add(new(key, language, language, null, comparedValue, CompareStatus.MissingInMain) { KeyInMain = inMain });
            }
        }
        return rows;
    }

    /// <summary>
    /// One edit that takes the compared text for <paramref name="rows"/>: a key the open project lacks is added with the
    /// compared text in every language taken, and other translations get the compared text, refused if the open project's
    /// text changed since the rows were made. Rows that cannot take anything are skipped; null when nothing is left.
    /// Languages only the compared project has must be added to the project first.
    /// </summary>
    public static WorkspaceEdit? TakeCompared(IEnumerable<CompareRow> rows, string? label = null)
    {
        var edit = new WorkspaceEdit { Label = label ?? "Took compared text" };
        var taken = rows.Where(r => r.CanTake && r.ComparedValue is not null).ToList();
        foreach (var key in taken.Where(r => !r.KeyInMain).GroupBy(r => r.Key, StringComparer.Ordinal))
            edit.AddKey(key.Key, key.GroupBy(r => r.Language, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().ComparedValue!, StringComparer.Ordinal));
        // A language added from the compared project starts empty.
        foreach (var row in taken.Where(r => r.KeyInMain))
            edit.SetValue(row.Key, row.Language, row.ComparedValue!, row.Value ?? string.Empty);
        return edit.Operations.Count == 0 ? null : edit;
    }

    /// <summary>The status a whole key shows: the first of missing, different, empty or same that one of its rows has.</summary>
    public static CompareStatus KeyStatus(IEnumerable<CompareRow> rows)
    {
        var statuses = rows.Select(r => r.Status).ToHashSet();
        foreach (var status in new[] { CompareStatus.MissingInMain, CompareStatus.MissingInCompared, CompareStatus.Different, CompareStatus.EmptyInMain, CompareStatus.EmptyInCompared })
            if (statuses.Contains(status)) return status;
        return CompareStatus.Same;
    }

    private static CompareStatus Status(string? value, string? compared) => (value, compared) switch
    {
        (null, _) => CompareStatus.MissingInMain,
        (_, null) => CompareStatus.MissingInCompared,
        _ when value == compared => CompareStatus.Same,
        ({ Length: 0 }, _) => CompareStatus.EmptyInMain,
        (_, { Length: 0 }) => CompareStatus.EmptyInCompared,
        _ => CompareStatus.Different,
    };

    private static string BaseLanguage(string code) => code.Split('-', '_')[0].ToLowerInvariant();
}
