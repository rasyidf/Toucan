using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Toucan.Avalonia.Locales;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.ViewModels;
using Toucan.Core.Models;

namespace Toucan.Avalonia.Views.Components;

/// <summary>
/// Project Properties → Resources: the project's files, the selected file's settings, how files are written, and a
/// preview. Laid out as settings cards like the other pages. Only providers declaring a setting expose an editor.
/// </summary>
public sealed class ResourceSettingsView : UserControl
{
    private readonly ResourceSettingsViewModel _model;
    private readonly ContentControl _details = new();
    private readonly ListBox _resources;
    private readonly TextBlock _result = new() { Classes = { "caption", "mono" }, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap };
    public ResourceSettingsView(ResourceSettingsViewModel model, Toucan.Avalonia.Services.IDialogService? dialogs = null)
    {
        _model = model;
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = Loc.T("Resources"), Classes = { "dialogTitle" }, Margin = new Thickness(0, 0, 0, 16) });

        // Files: the list, and the actions that add, detach or convert one.
        _resources = new ListBox { ItemsSource = model.Resources, DisplayMemberBinding = new global::Avalonia.Data.Binding("Label"), MaxHeight = 180, Background = global::Avalonia.Media.Brushes.Transparent };
        global::Avalonia.Automation.AutomationProperties.SetName(_resources, Loc.T("Resources"));
        _resources.SelectionChanged += (_, _) => ShowResource();
        var formats = new ComboBox { ItemsSource = model.TargetFormats.ToList(), DisplayMemberBinding = new global::Avalonia.Data.Binding("DisplayName"), SelectedIndex = 0, MinWidth = 200 };
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 6, LineSpacing = 6 };
        var add = new Button { Content = Loc.T("Add resource") }; add.Click += (_, _) => { if (formats.SelectedItem is Toucan.Core.Contracts.Services.ISaveStrategy f) _resources.SelectedItem = model.AddTarget(f.FormatId); }; buttons.Children.Add(add);
        var detach = new Button { Content = Loc.T("Detach") }; detach.Click += (_, _) => { if (_resources.SelectedItem is ResourceMappingDraft row && !model.IsProtected(row)) model.Resources.Remove(row); }; buttons.Children.Add(detach);
        var convert = new Button { Content = Loc.T("Convert to selected format") };
        convert.Click += (_, _) => { try { if (_resources.SelectedItem is ResourceMappingDraft row && formats.SelectedItem is Toucan.Core.Contracts.Services.ISaveStrategy f) _resources.SelectedItem = model.Convert(row, f.FormatId); } catch (Exception ex) when (ex is FormatException or InvalidOperationException) { _result.Text = ErrorReporter.LogOnly.Note(ex, "Converting the resource failed"); } };
        buttons.Children.Add(convert);
        var copyExternal = new Button { Content = Loc.T("Copy external resource…"), IsEnabled = dialogs != null };
        copyExternal.Click += async (_, _) =>
        {
            if (dialogs == null || formats.SelectedItem is not Toucan.Core.Contracts.Services.ISaveStrategy format) return;
            var path = await dialogs.SelectFileAsync(null, Loc.T("Select a resource to copy"));
            if (path != null) _resources.SelectedItem = model.CopyExternal(format.FormatId, path);
        };
        buttons.Children.Add(copyExternal);
        var files = Rows();
        if (model.Resources.Count > 0) files.Children.Add(Row(null, _resources, stacked: true));
        else files.Children.Add(Row(Loc.T("This legacy folder project has no exact resource mappings. Existing folder format preferences still apply."), null));
        files.Children.Add(Row(Loc.T("File format"), formats));
        files.Children.Add(Row(null, buttons, stacked: true));
        body.Children.Add(new SettingsGroup
        {
            Header = Loc.T("Files"),
            Content = files,
            Footer = Loc.T("Changes are staged until Save. Detaching or assigning a new destination retains the original file.")
        });

        // The selected file: its own settings, then how it is written.
        body.Children.Add(_details);

        // How every file is written unless a file says otherwise.
        body.Children.Add(new SettingsGroup { Header = Loc.T("Project serialization defaults"), Content = Options(null) });

        // Preview: what saving would write, before Save.
        var preview = new Button { Content = Loc.T("Preview serialized files") };
        preview.Click += (_, _) => { try { var plan = model.Preview(); _result.Text = string.Join("\n", plan.Diagnostics.Select(d => $"{d.Code}: {d.RelativePath} {d.Message}").Concat(plan.Preview)); } catch (Exception ex) when (ex is FormatException or IOException or InvalidOperationException) { _result.Text = ErrorReporter.LogOnly.Note(ex, "Previewing the resource files failed"); } };
        var previewRows = Rows();
        previewRows.Children.Add(Row(Loc.T("Preview serialized files"), preview));
        var resultRow = Row(null, new ScrollViewer { Content = _result, MaxHeight = 260 }, stacked: true);
        // The result row appears once there is a preview or an error to show.
        resultRow.IsVisible = false;
        _result.PropertyChanged += (_, e) => { if (e.Property == TextBlock.TextProperty) resultRow.IsVisible = !string.IsNullOrEmpty(_result.Text); };
        previewRows.Children.Add(resultRow);
        body.Children.Add(new SettingsGroup { Content = previewRows });

        Content = body; if (model.Resources.Count > 0) _resources.SelectedIndex = 0;
    }

    /// <summary>The rows of one card.</summary>
    private static StackPanel Rows() => new();

    /// <summary>A settings row; a row with no title shows its control at full width.</summary>
    private static SettingsRow Row(string? title, Control? control, string? description = null, bool stacked = false) =>
        new() { Title = title, Description = description, Content = control, Stacked = stacked || title is null };

    private void ShowResource()
    {
        _details.Content = null;
        if (_resources.SelectedItem is not ResourceMappingDraft row) return;
        var resource = row.Original.Resource;
        var rows = Rows();
        var isProtected = _model.IsProtected(row);
        rows.Children.Add(Row(Loc.T("File format"),
            new SelectableTextBlock { Text = $"{resource.FormatId} / {resource.Dialect ?? "default"} / {resource.Ownership}", VerticalAlignment = VerticalAlignment.Center },
            description: isProtected ? $"{resource.Id}\n{Loc.T("Generated from source. Edit the source and extract it again.")}" : resource.Id));
        if (!_model.IsExisting(row) && _model.Factory.GetResourceSaveStrategy(resource.FormatId) is Toucan.Core.Contracts.Services.IResourceDialectProvider dialects)
        {
            var choices = dialects.Dialects.Select(d => new DialectChoice(d.Id, Loc.T(d.Label))).ToList();
            var choice = new ComboBox { ItemsSource = choices, DisplayMemberBinding = new global::Avalonia.Data.Binding("Label"), SelectedItem = choices.FirstOrDefault(d => d.Id == row.Dialect), MinWidth = 200 };
            choice.SelectionChanged += (_, _) => { if (choice.SelectedItem is DialectChoice dialect) { row.Dialect = dialect.Id; if (dialect.Id == "formatjs-target") row.Options = row.Options with { Layout = ResourceLayout.Literal }; ShowResource(); } };
            rows.Children.Add(Row(Loc.T("Resource dialect"), choice));
        }
        Edit("File path", row.RelativePath, value => row.RelativePath = value);
        Edit("Package", row.Package, value => row.Package = value);
        Edit("Locale", row.Language, value => row.Language = value);
        Edit("Display prefix", row.SelectorPrefix, value => row.SelectorPrefix = value);
        var reload = new ToggleSwitch { IsChecked = row.ReloadInput, IsEnabled = !isProtected };
        reload.IsCheckedChanged += (_, _) => row.ReloadInput = reload.IsChecked == true;
        rows.Children.Add(Row(Loc.T("Reload input using selected encoding (save existing edits first)"), reload));

        var panel = new StackPanel();
        panel.Children.Add(new SettingsGroup { Header = row.Label, Content = rows });
        panel.Children.Add(new SettingsGroup { Header = Loc.T("Saving"), Content = Options(row) });
        _details.Content = panel;

        void Edit(string label, string value, Action<string> set)
        {
            var box = new TextBox { Text = value, IsReadOnly = isProtected, MinWidth = 260 };
            box.TextChanged += (_, _) => set(box.Text ?? "");
            rows.Children.Add(Row(Loc.T(label), box));
        }
    }
    private sealed record DialectChoice(string? Id, string Label);
    private sealed record OptionChoice(object? Value, string Label);
    private static string FieldLabel(string field) => field switch
    {
        "InputEncoding" => "Input encoding",
        "OutputEncoding" => "Output encoding",
        "SaveEmptyTranslations" => "Write empty translations",
        "UnicodeEscapes" => "Unicode escapes",
        "Indent" => "Indentation",
        "Order" => "Key order",
        "Layout" => "Key layout",
        "Delimiter" => "Key separator",
        "Arrays" => "Array handling",
        "Newline" => "Line endings",
        _ => field
    };
    private static string ValueLabel(string value) => value switch
    {
        "Literal" => "Literal keys",
        "Dotted" => "Dotted keys",
        "Nested" => "Nested keys",
        "Preserve" => "Preserve document setting",
        "Disabled" => "No arrays",
        "ContiguousIndexes" => "Convert contiguous numeric indexes",
        "None" => "Compact",
        "Space2" => "2 spaces",
        "Space4" => "4 spaces",
        "Tab" => "Tabs",
        "Always" => "Always escape Unicode",
        "Minimal" => "Minimal escaping",
        "Alphabetical" => "Alphabetical",
        "Lf" => "LF",
        "CrLf" => "CRLF",
        _ => value
    };
    /// <summary>One row per serialization setting: the choice, with what applies and where it comes from underneath.</summary>
    private StackPanel Options(ResourceMappingDraft? row)
    {
        var panel = Rows();
        var fields = row != null ? _model.Fields(row) : _model.Resources.SelectMany(r => _model.Fields(r)).ToHashSet();
        foreach (var property in typeof(ResourceOptions).GetProperties().Where(p => fields.Contains(p.Name)))
        {
            var value = property.GetValue(Current());
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            Control editor;
            if (type == typeof(string) && property.Name == "Delimiter")
            {
                var box = new TextBox { Text = value as string ?? "", PlaceholderText = Loc.T("Inherit"), MinWidth = 200 };
                box.TextChanged += (_, _) => Set(property, string.IsNullOrEmpty(box.Text) ? null : box.Text);
                editor = box;
            }
            else
            {
                var choices = new List<OptionChoice> { new(null, Loc.T("Inherit")) };
                if (type.IsEnum) choices.AddRange(Enum.GetValues(type).Cast<object>().Select(v => new OptionChoice(v, Loc.T(ValueLabel(v.ToString()!)))));
                else if (type == typeof(bool)) choices.AddRange([new(true, Loc.T("Yes")), new(false, Loc.T("No"))]);
                else choices.AddRange(new[] { "UTF-8", "UTF-8 BOM", "ISO-8859-1" }.Select(v => new OptionChoice(v, v)));
                var choice = new ComboBox { ItemsSource = choices, DisplayMemberBinding = new global::Avalonia.Data.Binding("Label"), SelectedItem = choices.FirstOrDefault(c => Equals(c.Value, value)) ?? choices[0], MinWidth = 200 };
                choice.SelectionChanged += (_, _) => { if (choice.SelectedItem is OptionChoice selected) Set(property, selected.Value); };
                editor = choice;
            }
            var setting = Row(Loc.T(FieldLabel(property.Name)), editor);
            void Refresh(object? sender, EventArgs args)
            {
                var source = _model.Origin(row, property.Name);
                // "Effective: Nested keys (detected)"; a format default needs no second "(format default)".
                setting.Description = property.GetValue(_model.Effective(row)) is { } applied
                    ? $"{Loc.T("Effective")}: {Loc.T(ValueLabel(applied.ToString()!))} ({Loc.T(source)})"
                    : $"{Loc.T("Effective")}: {Loc.T("Format default")}";
            }
            _model.OptionsChanged += Refresh; Refresh(null, EventArgs.Empty);
            panel.Children.Add(setting);
        }
        if (fields.Count == 0) panel.Children.Add(Row(Loc.T("This provider does not expose editable serialization settings."), null));
        return panel;
        ResourceOptions Current() => row?.Options ?? _model.Defaults;
        void Set(PropertyInfo property, object? value)
        {
            var options = Current() with { }; property.SetValue(options, value);
            if (row == null) _model.Defaults = options; else row.Options = options;
            _model.RefreshEffectiveOptions();
        }
    }
}
