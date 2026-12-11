using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Toucan.Avalonia.Locales;
using Toucan.Avalonia.Services;
using Toucan.Core.Models;
using Toucan.Core.Services;

namespace Toucan.Avalonia.Views.Components;

/// <summary>
/// Project Properties → Spelling: whether the project checks spelling, the dictionary library, and per language the
/// dictionary, fallback and word lists. Laid out as settings cards like the other pages.
/// </summary>
public sealed class SpellingSettingsView : UserControl
{
    private readonly ProjectSettings _settings;
    private readonly DictionaryRegistry _registry;
    private readonly IDialogService _dialogs;
    private readonly ListBox _packs = new() { MaxHeight = 130, Background = global::Avalonia.Media.Brushes.Transparent };
    private readonly TextBlock _status = new() { Classes = { "caption" }, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap };
    private readonly StackPanel _localeDetails = new();
    private SettingsRow? _packsRow;
    private CancellationTokenSource? _import;
    private string _locale;
    public SpellingSettingsView(ProjectSettings settings, DictionaryRegistry registry, IDialogService dialogs)
    {
        _settings = settings; _registry = registry; _dialogs = dialogs; _locale = settings.PrimaryLanguage;
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = Loc.T("Spelling"), Classes = { "dialogTitle" }, Margin = new Thickness(0, 0, 0, 16) });

        // On or off for this project.
        var enabled = new ToggleSwitch { IsChecked = settings.Spelling.Enabled };
        enabled.IsCheckedChanged += (_, _) => settings.Spelling.Enabled = enabled.IsChecked == true;
        var general = new StackPanel();
        general.Children.Add(Row(Loc.T("Check spelling in this project"), enabled));
        body.Children.Add(new SettingsGroup { Content = general });

        // The dictionary library, shared by every project on this computer.
        var importLocale = new TextBox { PlaceholderText = "en-US", MinWidth = 160 };
        var actions = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 6, LineSpacing = 6 };
        var import = new Button { Content = Loc.T("Import dictionary folder") }; import.Click += async (_, _) =>
        {
            var folder = await dialogs.SelectFolderAsync(null, Loc.T("Dictionary folder (.aff/.dic or .xcu)")); if (folder == null) return;
            var requestedLocale = string.IsNullOrWhiteSpace(importLocale.Text) ? null : importLocale.Text;
            using var cancellation = new CancellationTokenSource(); _import = cancellation; import.IsEnabled = false; _status.Text = Loc.T("Loading local dictionaries…");
            try { var packs = await Task.Run(() => registry.ImportFolderAsync(folder, requestedLocale, cancellation.Token)); _status.Text = $"{packs.Count} {Loc.T("dictionary pack(s) imported")}"; RefreshPacks(); RenderLocale(); }
            catch (OperationCanceledException) { _status.Text = Loc.T("Dictionary import cancelled."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or System.Xml.XmlException or InvalidOperationException) { _status.Text = ErrorReporter.LogOnly.Note(ex, "Importing dictionaries failed"); }
            finally { _import = null; import.IsEnabled = true; }
        }; actions.Children.Add(import);
        var cancel = new Button { Content = Loc.T("Cancel import") }; cancel.Click += (_, _) => _import?.Cancel(); actions.Children.Add(cancel);
        var remove = new Button { Content = Loc.T("Remove from library") }; remove.Click += (_, _) => { if (_packs.SelectedItem is DictionaryPack pack) { try { registry.Remove(pack.Id); RefreshPacks(); RenderLocale(); _status.Text = Loc.T("Pack removed from the registry. Local copied files are retained."); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _status.Text = ErrorReporter.LogOnly.Note(ex, "Removing the dictionary failed"); } } }; actions.Children.Add(remove);
        _packs.DisplayMemberBinding = new global::Avalonia.Data.Binding("Name");
        _packs.SelectionChanged += (_, _) => { if (_packs.SelectedItem is DictionaryPack pack) _status.Text = $"{pack.Name}\n{string.Join(", ", pack.Locales)}\n{pack.Origin}\n{pack.License}\nAFF SHA256 {pack.AffixSha256}\nDIC SHA256 {pack.DictionarySha256}\n{Loc.T("Notices")}: {string.Join(", ", pack.Notices)}"; };
        global::Avalonia.Automation.AutomationProperties.SetName(_packs, Loc.T("Local spelling"));
        var library = new StackPanel();
        _packsRow = Row(null, _packs);
        library.Children.Add(_packsRow);
        library.Children.Add(Row(Loc.T("Locale for a plain dictionary pair (optional)"), importLocale));
        library.Children.Add(Row(null, actions));
        var statusRow = Row(null, _status);
        // The status row appears once there is something to report (a load problem, an import, a pack's details).
        statusRow.IsVisible = false;
        _status.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) statusRow.IsVisible = !string.IsNullOrEmpty(_status.Text); };
        library.Children.Add(statusRow);
        body.Children.Add(new SettingsGroup
        {
            Header = Loc.T("Dictionary"),
            Content = library,
            Footer = Loc.T("Dictionary library imports, removals and user word lists apply immediately. Project settings apply when this dialog is saved. Imported packs are not approved for redistribution.")
        });

        // Per language: which dictionary, its fallback, and the word lists.
        var locales = (settings.ResourceDocuments.Count > 0 ? settings.ResourceDocuments.Select(d => settings.LanguageAliases?.GetValueOrDefault(d.Resource.Language) ?? d.Resource.Language) : settings.Languages).Distinct().ToList();
        _locale = locales.Contains(settings.PrimaryLanguage) ? settings.PrimaryLanguage : locales.FirstOrDefault() ?? settings.PrimaryLanguage;
        var locale = new ComboBox { ItemsSource = locales, SelectedItem = _locale, MinWidth = 160 };
        locale.SelectionChanged += (_, _) => { if (locale.SelectedItem is string selected) { _locale = selected; RenderLocale(); } };
        var language = new StackPanel();
        language.Children.Add(Row(Loc.T("Locale"), locale));
        language.Children.Add(_localeDetails);
        body.Children.Add(new SettingsGroup { Header = Loc.T("Language"), Content = language });

        Content = body; RefreshPacks(); RenderLocale();
        DetachedFromVisualTree += (_, _) => _import?.Cancel();
    }

    /// <summary>A settings row; a row with no title shows its control at full width.</summary>
    private static SettingsRow Row(string? title, Control? control, string? description = null, bool stacked = false) =>
        new() { Title = title, Description = description, Content = control, Stacked = stacked || title is null };

    private void RefreshPacks() { _packs.ItemsSource = _registry.Packs; if (_packsRow is not null) _packsRow.IsVisible = _registry.Packs.Count > 0; if (_registry.LoadStatus.Length > 0) _status.Text = _registry.LoadStatus; }
    private sealed record PackChoice(string Id, string Label);
    private void RenderLocale()
    {
        _localeDetails.Children.Clear();
        string locale;
        try { locale = DictionaryRegistry.NormalizeLocale(_locale); }
        catch (FormatException ex) { _status.Text = ex.Message; return; } // A locale the user typed: shown, not logged.
        var fallback = new TextBox { Text = _settings.Spelling.Fallbacks.GetValueOrDefault(locale) ?? "", MinWidth = 160 };
        var choices = new[] { new PackChoice("", Loc.T("Automatic exact match")) }.Concat(_registry.Packs.Select(p => new PackChoice(p.Id, p.Name + " · " + string.Join(", ", p.Locales) + " · " + p.Id[..8]))).ToList();
        var assigned = new ComboBox { ItemsSource = choices, DisplayMemberBinding = new global::Avalonia.Data.Binding("Label"), SelectedItem = choices.FirstOrDefault(p => p.Id == _settings.Spelling.Assignments.GetValueOrDefault(locale)) ?? choices[0], MinWidth = 200 };
        // Which dictionary this language ends up using, under the choice.
        var dictionary = Row(Loc.T("Dictionary"), assigned);
        fallback.TextChanged += (_, _) => { if (string.IsNullOrWhiteSpace(fallback.Text)) _settings.Spelling.Fallbacks.Remove(locale); else _settings.Spelling.Fallbacks[locale] = fallback.Text; UpdateResolution(); };
        assigned.SelectionChanged += (_, _) => { if (assigned.SelectedItem is PackChoice choice) { if (choice.Id.Length == 0) _settings.Spelling.Assignments.Remove(locale); else _settings.Spelling.Assignments[locale] = choice.Id; UpdateResolution(); } };
        _localeDetails.Children.Add(dictionary);
        _localeDetails.Children.Add(Row(Loc.T("Explicit fallback locale (empty means exact locale only)"), fallback));

        var projectWords = new TextBox { Text = string.Join('\n', _settings.Spelling.Words.GetValueOrDefault(locale) ?? []), AcceptsReturn = true, MinHeight = 80, MaxHeight = 160 };
        projectWords.TextChanged += (_, _) => _settings.Spelling.Words[locale] = Lines(projectWords.Text);
        _localeDetails.Children.Add(Row(Loc.T("Project word list (one word per line)"), projectWords, stacked: true));

        var userWords = new TextBox { Text = string.Join('\n', _registry.UserWords(locale)), AcceptsReturn = true, MinHeight = 80, MaxHeight = 160 };
        _localeDetails.Children.Add(Row(Loc.T("User word list (one word per line)"), userWords, stacked: true));
        var saveWords = new Button { Content = Loc.T("Save user word list") }; saveWords.Click += (_, _) => { try { _registry.SetUserWords(locale, Lines(userWords.Text)); _status.Text = Loc.T("User word list saved."); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException) { _status.Text = ErrorReporter.LogOnly.Note(ex, "Saving the word list failed"); } };
        _localeDetails.Children.Add(Row(null, saveWords));
        UpdateResolution();
        void UpdateResolution() { try { dictionary.Description = _registry.Resolve(locale, _settings.Spelling).Status; } catch (FormatException ex) { dictionary.Description = ex.Message; } } // A fallback locale still being typed: shown, not logged.
    }
    private static List<string> Lines(string? text) => (text ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();
}
