using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toucan.Avalonia.Locales;
using Toucan.Core.Models;
using Toucan.Core.Services;

namespace Toucan.Avalonia.ViewModels;

/// <summary>Labels for <see cref="CompareStatus"/>, shared by the compared cards and the sync dialog.</summary>
public static class CompareText
{
    /// <summary>What <paramref name="status"/> means for one translation, naming the compared project.</summary>
    public static string Status(CompareStatus status, string compared) => status switch
    {
        CompareStatus.Same => Loc.T("Same"),
        CompareStatus.Different => Loc.T("Different"),
        CompareStatus.EmptyInMain => Loc.T("Untranslated here"),
        CompareStatus.EmptyInCompared => Loc.Format("Untranslated in {0}", compared),
        CompareStatus.MissingInMain => Loc.T("Not in this project"),
        _ => Loc.Format("Not in {0}", compared),
    };

    /// <summary>A style class for the status badge: same, differs, missing.</summary>
    public static string Kind(CompareStatus status) => status switch
    {
        CompareStatus.Same => "same",
        CompareStatus.Different => "differs",
        _ => "missing",
    };
}

/// <summary>One language of a compared card: this project's text, the compared text, and taking it.</summary>
public sealed partial class CompareRowViewModel(CompareRow row, string comparedName, Func<IReadOnlyList<CompareRow>, Task> take) : ObservableObject
{
    public CompareRow Row { get; } = row;
    public string Language => Row.Language;

    /// <summary>"en", or "en ← en-US" when the compared project names the language differently.</summary>
    public string LanguageText => Row.ComparedLanguage.Length == 0 || Row.ComparedLanguage == Row.Language ? Row.Language : $"{Row.Language} ← {Row.ComparedLanguage}";
    public string ComparedText => Row.ComparedValue is null ? Loc.T("(no such key)") : Row.ComparedValue.Length == 0 ? Loc.T("(untranslated)") : Row.ComparedValue;
    public bool HasComparedText => !string.IsNullOrEmpty(Row.ComparedValue);
    public string StatusText => CompareText.Status(Row.Status, comparedName);
    public bool IsSame => Row.Status == CompareStatus.Same;
    public bool IsDifferent => Row.Status == CompareStatus.Different;
    public bool IsMissing => !IsSame && !IsDifferent;
    public bool CanTake => Row.CanTake && HasComparedText;
    public string AccessibleName => $"{LanguageText}: {ComparedText}, {StatusText}";

    /// <summary>Puts the compared text in this project (adds the key or language when this project lacks it).</summary>
    [RelayCommand]
    private Task Take() => take([Row]);
}

/// <summary>
/// The compared side of one editor card: the compared project's text for the card's key in every compared language. It
/// follows edits made on the card, so the status updates as the user types.
/// </summary>
public sealed partial class CompareGroupViewModel : ObservableObject, IDisposable
{
    private readonly ComparedSession _session;
    private readonly IReadOnlyList<TranslationItemViewModel> _items;
    private readonly IReadOnlyList<string> _keys;

    internal CompareGroupViewModel(ComparedSession session, string key, IReadOnlyList<TranslationItemViewModel> items)
    {
        _session = session;
        Key = key;
        _items = items;
        _keys = items.Count == 0 ? [key] : items.Select(i => i.Model.Namespace).Append(key).Distinct(StringComparer.Ordinal).ToList();
        foreach (var item in _items) item.PropertyChanged += OnItemChanged;
        Refresh();
    }

    public string Key { get; }
    public string ComparedName => _session.Project.Name;
    public ObservableCollection<CompareRowViewModel> Rows { get; } = [];

    [ObservableProperty] private string statusText = string.Empty;
    [ObservableProperty] private bool isSame;
    [ObservableProperty] private bool canTakeAll;

    /// <summary>The key exists only in the compared project.</summary>
    public bool IsOnlyCompared => _items.Count == 0;

    /// <summary>The compared project has no such key: there is nothing to show beside this card.</summary>
    [ObservableProperty] private bool isMissingThere;

    /// <summary>Recomputes the rows from the card's current text.</summary>
    public void Refresh()
    {
        var rows = ProjectComparison.Compare(_items.Select(i => Snapshot(i)), _session.Project, _session.Map, _keys);
        Rows.Clear();
        foreach (var row in rows) Rows.Add(new CompareRowViewModel(row, ComparedName, _session.TakeAsync));
        var status = ProjectComparison.KeyStatus(rows);
        StatusText = CompareText.Status(status, ComparedName);
        IsSame = status == CompareStatus.Same;
        IsMissingThere = rows.Count > 0 && rows.All(r => r.Status == CompareStatus.MissingInCompared);
        CanTakeAll = Rows.Any(r => r.CanTake);
    }

    /// <summary>Takes the compared text for every language of this card that differs or is missing here.</summary>
    [RelayCommand]
    private Task TakeAll() => _session.TakeAsync(Rows.Where(r => r.CanTake).Select(r => r.Row).ToList());

    private static TranslationItem Snapshot(TranslationItemViewModel item) =>
        new() { Namespace = item.Model.Namespace, Language = item.Model.Language, Value = item.Value };

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TranslationItemViewModel.Value)) Refresh();
    }

    public void Dispose()
    {
        foreach (var item in _items) item.PropertyChanged -= OnItemChanged;
    }
}

/// <summary>A loaded compared project with its language map: what the compared cards and the sync dialog read.</summary>
internal sealed class ComparedSession(ComparedProject project, IReadOnlyDictionary<string, string> map, Func<IReadOnlyList<CompareRow>, Task> take)
{
    public ComparedProject Project { get; } = project;
    public IReadOnlyDictionary<string, string> Map { get; } = map;
    public Task TakeAsync(IReadOnlyList<CompareRow> rows) => take(rows);
}

/// <summary>One language pairing in the compare header: which compared language this project's language is compared with.</summary>
public sealed partial class CompareLanguageViewModel : ObservableObject
{
    private readonly Action _changed;

    public CompareLanguageViewModel(string language, IReadOnlyList<string> choices, string? compared, Action changed)
    {
        Language = language;
        Choices = [NotCompared, .. choices];
        selected = compared ?? NotCompared;
        _changed = changed;
    }

    /// <summary>The choice that leaves a language out of the comparison.</summary>
    public static string NotCompared => Loc.T("(not compared)");

    public string Language { get; }
    public IReadOnlyList<string> Choices { get; }

    [ObservableProperty] private string selected;

    /// <summary>The compared language, or null when not compared.</summary>
    public string? Compared => Selected == NotCompared ? null : Selected;

    partial void OnSelectedChanged(string value) => _changed();
}

/// <summary>
/// The compare session shown above the editor: the compared project's name and folder, the language pairing, the keys only it
/// has, and the commands to sync, reload and stop comparing. The open project owns it; it is never saved as a project.
/// </summary>
public sealed partial class CompareViewModel : ObservableObject
{
    private readonly ComparedSession _session;

    internal CompareViewModel(ComparedProject project, IReadOnlyDictionary<string, string> map, IEnumerable<string> languages,
        Func<IReadOnlyList<CompareRow>, Task> take, Action<IReadOnlyDictionary<string, string>> mapChanged)
    {
        _session = new ComparedSession(project, map, take);
        foreach (var language in languages)
            Languages.Add(new CompareLanguageViewModel(language, project.Languages, map.GetValueOrDefault(language), () =>
                mapChanged(Languages.Where(l => l.Compared is not null).ToDictionary(l => l.Language, l => l.Compared!, StringComparer.Ordinal))));
    }

    public ComparedProject Project => _session.Project;
    public IReadOnlyDictionary<string, string> Map => _session.Map;
    public string Name => Project.Name;
    public string Folder => Project.Folder;
    public string Title => Loc.Format("Compared: {0}", Name);
    public ObservableCollection<CompareLanguageViewModel> Languages { get; } = [];

    /// <summary>Keys only the compared project has, as cards to add from.</summary>
    public ObservableCollection<CompareGroupViewModel> OnlyInCompared { get; } = [];

    [ObservableProperty] private string summary = string.Empty;

    /// <summary>The editor lists the keys only the compared project has instead of this project's keys.</summary>
    [ObservableProperty] private bool showOnlyInCompared;

    public bool HasOnlyInCompared => OnlyInCompared.Count > 0;
    public string OnlyInComparedText => Loc.Format("Only in {0} ({1})", Name, OnlyInCompared.Count);

    /// <summary>The compared side of an editor card.</summary>
    public CompareGroupViewModel ForGroup(LanguageGroupViewModel group) => new(_session, group.Namespace, group.AllItems.ToList());

    /// <summary>Counts the differences over the whole project and lists the keys only the compared project has.</summary>
    public void Refresh(IReadOnlyList<TranslationItem> translations)
    {
        var rows = ProjectComparison.Compare(translations, Project, Map);
        foreach (var old in OnlyInCompared) old.Dispose();
        OnlyInCompared.Clear();
        foreach (var key in rows.Where(r => !r.KeyInMain).Select(r => r.Key).Distinct(StringComparer.Ordinal))
            OnlyInCompared.Add(new CompareGroupViewModel(_session, key, []));
        var different = rows.Where(r => r.KeyInMain).GroupBy(r => r.Key, StringComparer.Ordinal).Count(g => ProjectComparison.KeyStatus(g) != CompareStatus.Same);
        Summary = Loc.Format("{0} keys differ · {1} only in {2}", different, OnlyInCompared.Count, Name);
        if (OnlyInCompared.Count == 0) ShowOnlyInCompared = false;
        OnPropertyChanged(nameof(HasOnlyInCompared));
        OnPropertyChanged(nameof(OnlyInComparedText));
    }
}

/// <summary>One translation in the sync dialog, with the checkbox that takes it.</summary>
public sealed partial class CompareSyncRowViewModel(CompareRow row, string comparedName) : ObservableObject
{
    public CompareRow Row { get; } = row;
    public string Key => Row.Key;
    public string Language => Row.Language;
    public string StatusText => CompareText.Status(Row.Status, comparedName);
    public string ValueText => Row.Value ?? string.Empty;
    public string ComparedText => Row.ComparedValue ?? string.Empty;
    public string AccessibleName => $"{Key} ({Language}), {StatusText}";

    [ObservableProperty] private bool include;

    /// <summary>Shown under the current filters.</summary>
    [ObservableProperty] private bool isVisible = true;
}

/// <summary>A language in the sync dialog: whether its translations are synced, and whether it is new to this project.</summary>
public sealed partial class CompareSyncLanguageViewModel(string language, string compared, bool isNew) : ObservableObject
{
    public string Language { get; } = language;
    public string Compared { get; } = compared;
    public bool IsNew { get; } = isNew;
    public string Text => IsNew ? Loc.Format("{0} (new language)", Language) : Compared == Language ? Language : $"{Language} ← {Compared}";

    [ObservableProperty] private bool include = !isNew;
}

/// <summary>
/// The bulk sync from the compared project: pick languages and kinds of difference, review every translation it would
/// take, and apply them as one edit. Text that differs is left out unless the user includes it; missing and untranslated
/// text is included.
/// </summary>
public sealed partial class CompareSyncViewModel : ObservableObject
{
    public CompareSyncViewModel(string comparedName, IReadOnlyList<CompareRow> rows, IReadOnlyDictionary<string, string> map)
    {
        ComparedName = comparedName;
        var taken = rows.Where(r => r.CanTake && !string.IsNullOrEmpty(r.ComparedValue)).ToList();
        foreach (var language in taken.Select(r => (r.Language, r.ComparedLanguage)).Distinct().OrderBy(l => l.Language, StringComparer.Ordinal))
        {
            var row = new CompareSyncLanguageViewModel(language.Language, language.ComparedLanguage, !map.ContainsKey(language.Language));
            row.PropertyChanged += (_, _) => Filter();
            Languages.Add(row);
        }
        foreach (var row in taken)
        {
            var vm = new CompareSyncRowViewModel(row, comparedName) { Include = row.Status != CompareStatus.Different };
            vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(CompareSyncRowViewModel.Include)) OnPropertyChanged(nameof(Summary)); };
            Rows.Add(vm);
        }
        Filter();
    }

    public string ComparedName { get; }
    public string Title => Loc.Format("Sync from {0}", ComparedName);
    public ObservableCollection<CompareSyncLanguageViewModel> Languages { get; } = [];
    public ObservableCollection<CompareSyncRowViewModel> Rows { get; } = [];
    public bool HasRows => Rows.Count > 0;

    [ObservableProperty] private bool showMissingKeys = true;
    [ObservableProperty] private bool showUntranslated = true;
    [ObservableProperty] private bool showDifferent = true;

    partial void OnShowMissingKeysChanged(bool value) => Filter();
    partial void OnShowUntranslatedChanged(bool value) => Filter();
    partial void OnShowDifferentChanged(bool value) => Filter();

    /// <summary>The rows that will be applied: included, and shown under the current filters.</summary>
    public IReadOnlyList<CompareRow> Selected => Rows.Where(r => r.Include && r.IsVisible).Select(r => r.Row).ToList();

    /// <summary>Languages only the compared project has, which applying adds to this project.</summary>
    public IReadOnlyList<string> NewLanguages => Languages.Where(l => l.IsNew && l.Include && Selected.Any(r => r.Language == l.Language)).Select(l => l.Language).ToList();

    public string Summary
    {
        get
        {
            var selected = Selected;
            return Loc.Format("{0} translations to take · {1} keys to add · {2} new languages",
                selected.Count, selected.Where(r => !r.KeyInMain).Select(r => r.Key).Distinct(StringComparer.Ordinal).Count(), NewLanguages.Count);
        }
    }

    /// <summary>Set when the dialog closes with Apply.</summary>
    public bool Confirmed { get; private set; }

    public event EventHandler? CloseRequested;

    [RelayCommand] private void IncludeAll() { foreach (var r in Rows.Where(r => r.IsVisible)) r.Include = true; }
    [RelayCommand] private void ExcludeAll() { foreach (var r in Rows.Where(r => r.IsVisible)) r.Include = false; }

    [RelayCommand]
    private void Apply()
    {
        Confirmed = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
    {
        Confirmed = false;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Filter()
    {
        var languages = Languages.Where(l => l.Include).Select(l => l.Language).ToHashSet(StringComparer.Ordinal);
        foreach (var row in Rows)
            row.IsVisible = languages.Contains(row.Language) && row.Row.Status switch
            {
                CompareStatus.MissingInMain => ShowMissingKeys,
                CompareStatus.EmptyInMain => ShowUntranslated,
                _ => ShowDifferent,
            };
        OnPropertyChanged(nameof(Summary));
    }
}
