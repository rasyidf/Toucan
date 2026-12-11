using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toucan.Avalonia.Services;
using Toucan.Core.Models;
using Toucan.Core.Services;

namespace Toucan.Avalonia.ViewModels;

/// <summary>
/// One card in the translation editor: a key (namespace) with its value in every language.
/// Plural keys (key_one, key_other, ...) are merged into a single card with one section per category.
/// </summary>
public partial class LanguageGroupViewModel : ObservableObject, IDisposable
{
    private readonly Func<TranslationItem, TranslationItemViewModel> _translationItemFactory;
    private readonly string? _primaryLanguage;

    public LanguageGroupViewModel(string ns, Func<TranslationItem, TranslationItemViewModel>? translationItemFactory = null, string? primaryLanguage = null)
    {
        Namespace = ns;
        _primaryLanguage = primaryLanguage;
        _translationItemFactory = translationItemFactory ?? (ti => new TranslationItemViewModel(ti));
    }

    public string Namespace { get; }
    public Guid? EntryId { get; init; }
    public string? StructuredName { get; init; }
    public string? StructuredParent { get; init; }
    public string SourceOrigins { get; init; } = string.Empty;
    public bool HasSourceOrigins => SourceOrigins.Length > 0;

    /// <summary>Last segment of the key, shown prominently on the card.</summary>
    public string ShortName => StructuredName ?? (Namespace.Contains('.', StringComparison.Ordinal) ? Namespace[(Namespace.LastIndexOf('.') + 1)..] : Namespace);

    /// <summary>Parent path of the key (everything before the last dot), shown dimmed.</summary>
    public string ParentPath => StructuredParent ?? (Namespace.Contains('.', StringComparison.Ordinal) ? Namespace[..Namespace.LastIndexOf('.')] : string.Empty);

    /// <summary>Parent path including the trailing dot, for inline display before <see cref="ShortName"/>.</summary>
    public string ParentPrefix => ParentPath.Length > 0 ? ParentPath + "." : string.Empty;

    public ObservableCollection<TranslationItemViewModel> Translations { get; } = [];

    public ObservableCollection<PluralVariantGroup> PluralVariants { get; } = [];

    public bool IsPluralGroup => PluralVariants.Count > 0;

    /// <summary>All item view models on this card, including plural variants.</summary>
    public IEnumerable<TranslationItemViewModel> AllItems => Translations.Concat(PluralVariants.SelectMany(v => v.Translations));

    [ObservableProperty]
    private bool isDirty;

    /// <summary>The compared project's side of this card while a project is compared; null otherwise.</summary>
    [ObservableProperty]
    private CompareGroupViewModel? compared;

    partial void OnComparedChanged(CompareGroupViewModel? oldValue, CompareGroupViewModel? newValue) => oldValue?.Dispose();

    [ObservableProperty]
    private bool isSelectedForBulk;

    /// <summary>Raised when the card's "translate" action is clicked.</summary>
    public event EventHandler? TranslateRequested;

    public void LoadTranslations(IEnumerable<TranslationItem> items)
    {
        DisposeItems();
        Translations.Clear();
        foreach (var t in OrderByPrimary(items))
            Translations.Add(CreateRow(t));
        ApplySourceText(Translations, loading: true);
        ObserveRows(Translations);
    }

    public void LoadPluralVariants(IEnumerable<IGrouping<string, TranslationItem>> variantGroups)
    {
        DisposeItems();
        PluralVariants.Clear();
        foreach (var group in variantGroups)
        {
            var variant = new PluralVariantGroup
            {
                Category = PluralService.GetCategory(group.Key) ?? group.Key,
                FullNamespace = group.Key
            };
            foreach (var t in OrderByPrimary(group))
                variant.Translations.Add(CreateRow(t));
            ApplySourceText(variant.Translations, loading: true);
            ObserveRows(variant.Translations);
            PluralVariants.Add(variant);
        }
        OnPropertyChanged(nameof(IsPluralGroup));
    }

    /// <summary>
    /// Give each target the current primary value. Source edits and model refreshes reuse this path,
    /// keeping placeholder warnings current without refreshing target editor values or caret positions.
    /// </summary>
    private void ApplySourceText(IReadOnlyList<TranslationItemViewModel> rows, bool loading = false)
    {
        var primary = _primaryLanguage ?? StatusBarService.Instance.ViewModel?.DefaultLanguage;
        if (rows.Count == 0) return;
        // OrderByPrimary puts the primary language first when it is known; fall back to the first row.
        var source = string.IsNullOrEmpty(primary)
            ? rows[0]
            : rows.FirstOrDefault(r => string.Equals(r.Language, primary, StringComparison.OrdinalIgnoreCase)) ?? rows[0];
        foreach (var row in rows)
        {
            var text = ReferenceEquals(row, source) ? null : source.Value;
            if (loading) row.SetLoadedSourceText(text);
            else row.SourceText = text;
        }
    }

    private TranslationItemViewModel CreateRow(TranslationItem item)
    {
        var row = _translationItemFactory(item);
        row.PropertyChanged += OnRowPropertyChanged;
        return row;
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TranslationItemViewModel.Value) || sender is not TranslationItemViewModel row) return;
        if (Translations.Contains(row)) ApplySourceText(Translations);
        else
            foreach (var variant in PluralVariants)
                if (variant.Translations.Contains(row)) ApplySourceText(variant.Translations);
    }

    private IEnumerable<TranslationItem> OrderByPrimary(IEnumerable<TranslationItem> items)
    {
        var primary = _primaryLanguage ?? StatusBarService.Instance.ViewModel?.DefaultLanguage;
        return string.IsNullOrEmpty(primary)
            ? items.OrderBy(o => o.Language, StringComparer.Ordinal)
            : items.OrderBy(o => string.Equals(o.Language, primary, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                   .ThenBy(o => o.Language, StringComparer.Ordinal);
    }

    private void ObserveRows(IEnumerable<TranslationItemViewModel> rows)
    {
        // Rows are validated when their page is shown (MainWindowViewModel.ScheduleShownValidation), not here: a project
        // builds a card for every key, and validating every row as it was built made opening large projects quadratic.
        foreach (var row in rows) row.PropertyChanged += OnRowChanged;
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TranslationItemViewModel.Value)) return;
        if (sender is not TranslationItemViewModel { HasSource: false } source) return;
        var rows = IsPluralGroup
            ? PluralVariants.FirstOrDefault(v => v.Translations.Contains(source))?.Translations
            : Translations;
        if (rows is null) return;
        foreach (var row in rows)
            if (!ReferenceEquals(row, source)) row.SourceText = source.Value;
    }

    [RelayCommand]
    private void TranslateKey() => TranslateRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private Task CopyNamespace() => PlatformService.SetClipboardTextAsync(Namespace);

    public void FlushEdits()
    {
        foreach (var item in AllItems) item.Flush();
    }

    private void DisposeItems()
    {
        foreach (var item in AllItems)
        {
            item.PropertyChanged -= OnRowPropertyChanged;
            item.Dispose();
        }
    }

    public void Dispose()
    {
        Compared = null;
        DisposeItems();
        GC.SuppressFinalize(this);
    }
}

/// <summary>A single plural variant (e.g. "one") with its translations across languages.</summary>
public class PluralVariantGroup
{
    public string Category { get; set; } = string.Empty;
    public string FullNamespace { get; set; } = string.Empty;
    public ObservableCollection<TranslationItemViewModel> Translations { get; } = [];
}
