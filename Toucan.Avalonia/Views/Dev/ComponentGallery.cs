using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using Toucan.Avalonia.Views.Components;

namespace Toucan.Avalonia.Views.Dev;

/// <summary>An interaction state the gallery can force on a specimen without a pointer or keyboard.</summary>
public enum SpecimenState
{
    Rest,
    Hover,
    Pressed,
    Focus,
    Disabled,
}

/// <summary>One sample of a shared component class (Styles/Components), built fresh for every state it is shown in.</summary>
/// <param name="Group">The heading it is listed under.</param>
/// <param name="Name">The selector it demonstrates, such as <c>Button.icon.small</c>.</param>
/// <param name="Build">Creates the sample.</param>
/// <param name="Target">The control inside the sample that receives the forced state, when it is not the sample itself (a list item in its list).</param>
public sealed record Specimen(string Group, string Name, Func<Control> Build, Func<Control, Control>? Target = null);

/// <summary>A rendered cell of the state matrix: the specimen, the state forced on it, and the control that shows it.</summary>
public sealed record StateCell(Specimen Specimen, SpecimenState State, Control Cell, Control Target);

/// <summary>
/// The component gallery's content, shared by the developer gallery window and the theme tests:
/// a state matrix that shows every interactive component class at rest, hovered, pressed, focused and disabled,
/// and a page of static samples (typography, surfaces, settings, toolbars).
/// </summary>
public static class ComponentGallery
{
    /// <summary>The states shown as columns of the matrix, in order.</summary>
    public static IReadOnlyList<SpecimenState> States { get; } = Enum.GetValues<SpecimenState>();

    /// <summary>Every interactive component class with a style of its own, grouped as the matrix lists them.</summary>
    public static IReadOnlyList<Specimen> Specimens { get; } =
    [
        new("Buttons", "Button", () => new Button { Content = "Default" }),
        new("Buttons", "Button.accent", () => new Button { Content = "Accent", Classes = { "accent" } }),
        new("Buttons", "Button.link", () => new Button { Content = "Link", Classes = { "link" } }),
        new("Buttons", "Button.icon", () => Icon(new Button { Classes = { "icon" } }, FASymbol.Add)),
        new("Buttons", "Button.icon.small", () => Icon(new Button { Classes = { "icon", "small" } }, FASymbol.Delete)),
        new("Buttons", "Button.row", () => new Button { Content = "Row button", Classes = { "row" }, Width = 180 }),
        new("Buttons", "Button.row.match", () => new Button { Content = "Matching value", Classes = { "row", "match" }, Width = 180 }),
        new("Buttons", "Button.row.match.selected", () => new Button { Content = "Selected match", Classes = { "row", "match", "selected" }, Width = 180 }),
        new("Buttons", "Button.bulk", () => new Button { Content = "Bulk", Classes = { "bulk" } }),
        new("Buttons", "Button.bulk.accent", () => new Button { Content = "Bulk accent", Classes = { "bulk", "accent" } }),
        new("Buttons", "Button.icon.small.settingsAction", () => Icon(new Button { Classes = { "icon", "small", "settingsAction" } }, FASymbol.Undo)),
        new("Buttons", "Button.inspectorAction", () => new Button { Content = "Inspector action", Classes = { "inspectorAction" } }),
        new("Buttons", "Button.providerRow", () => new Button { Content = "DeepL", Classes = { "providerRow" }, Width = 180 }),
        new("Buttons", "Button.providerRow.selected", () => new Button { Content = "Google", Classes = { "providerRow", "selected" }, Width = 180 }),
        new("Buttons", "Button.swatch", () => new Button { Classes = { "swatch" }, Background = Brushes.SteelBlue }),
        new("Toggles", "ToggleButton.option", () => new ToggleButton { Content = "Aa", Classes = { "option" } }),
        new("Toggles", "ToggleButton.option:checked", () => new ToggleButton { Content = "Aa", Classes = { "option" }, IsChecked = true }),
        new("Toggles", "ToggleButton.icon", () => Icon(new ToggleButton { Classes = { "icon" } }, FASymbol.Pin)),
        new("Toggles", "ToggleButton.icon:checked", () => Icon(new ToggleButton { Classes = { "icon" }, IsChecked = true }, FASymbol.Pin)),
        new("Toggles", "ToggleButton.icon.small", () => Icon(new ToggleButton { Classes = { "icon", "small" } }, FASymbol.ChevronRight)),
        new("Toggles", "ToggleButton.icon.small.settingsAction", () => Icon(new ToggleButton { Classes = { "icon", "small", "settingsAction" } }, FASymbol.Pin)),
        new("Navigation", "Button.segment", () => new Button { Content = "Review", Classes = { "segment" } }),
        new("Navigation", "Button.segment.active", () => new Button { Content = "Edit", Classes = { "segment", "active" } }),
        new("Navigation", "Button.modeTab", () => new Button { Content = "Audit", Classes = { "modeTab" } }),
        new("Navigation", "Button.modeTab.active", () => new Button { Content = "Editor", Classes = { "modeTab", "active" } }),
        new("Navigation", "Button.activity", () => Icon(new Button { Classes = { "activity" } }, FASymbol.Find)),
        new("Navigation", "Button.activity.active", () => Icon(new Button { Classes = { "activity", "active" } }, FASymbol.Folder)),
        new("Navigation", "Button.page", () => new Button { Content = "2", Classes = { "page" } }),
        new("Navigation", "Button.page.current", () => new Button { Content = "1", Classes = { "page", "current" } }),
        new("Navigation", "Button.pager", () => Icon(new Button { Classes = { "pager" } }, FASymbol.ChevronRight)),
        new("Navigation", "Button.palettePill", () => new Button { Content = "Search commands…", Classes = { "palettePill" }, Width = 200 }),
        new("Navigation", "Button.saveState", () => new Button { Content = "Saved", Classes = { "saveState" } }),
        new("Navigation", "Button.saveState.dirty", () => new Button { Content = "Unsaved", Classes = { "saveState", "dirty" } }),
        new("Navigation", "ListBox.settingsNav item", () => List("settingsNav", "Appearance"), Item),
        new("Navigation", "ListBox.settingsNav item:selected", () => List("settingsNav", "Editor", selected: true), Item),
        new("Inputs", "TextBox", () => new TextBox { PlaceholderText = "Text box", Width = 180 }),
        new("Inputs", "TextBox.translation", () => new TextBox { Text = "Translation value", Classes = { "translation" }, Width = 180 }),
        new("Inputs", "TextBox.translation.empty", () => new TextBox { Classes = { "translation", "empty" }, Width = 180 }),
        new("Inputs", "TextBox.translation.invalid", () => new TextBox { Text = "Invalid", Classes = { "translation", "invalid" }, Width = 180 }),
        new("Inputs", "TextBox.cell", () => new TextBox { Text = "cell", Classes = { "cell" }, Width = 120 }),
        new("Inputs", "TextBox.filterInput", () => new TextBox { PlaceholderText = "Filter keys", Classes = { "filterInput" }, Width = 180 }),
        new("Inputs", "ComboBox", () => new ComboBox { ItemsSource = new[] { "Combo box" }, SelectedIndex = 0, Width = 160 }),
        new("Inputs", "CheckBox", () => new CheckBox { Content = "Check box", IsChecked = true }),
        new("Inputs", "CheckBox.form", () => new CheckBox { Content = "Form check", Classes = { "form" } }),
        new("Inputs", "ToggleSwitch.settingsToggle", () => new ToggleSwitch { Classes = { "settingsToggle" }, IsChecked = true }),
    ];

    /// <summary>
    /// Puts <paramref name="state"/> on <paramref name="target"/> the way pointer, keyboard or a binding would.
    /// Controls reset some pseudo-classes (<c>:pressed</c>) when they attach, so the state is applied again once
    /// attached; keyboard focus also gets the control's own focus adorner, which the theme draws outside the control.
    /// </summary>
    public static void Force(Control target, SpecimenState state)
    {
        Apply(target, state);
        if (state is SpecimenState.Rest or SpecimenState.Disabled) return;
        target.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            Apply(target, state);
            // The same template the control would get from keyboard focus: its own, else the layer's default.
            var template = target.FocusAdorner ?? AdornerLayer.GetAdornerLayer(target)?.DefaultFocusAdorner;
            if (state == SpecimenState.Focus && template?.Build() is { } ring)
            {
                ring.IsHitTestVisible = false;
                AdornerLayer.SetAdorner(target, ring);
            }
        }, DispatcherPriority.Loaded);
    }

    private static void Apply(Control target, SpecimenState state)
    {
        var pseudo = (IPseudoClasses)target.Classes;
        switch (state)
        {
            case SpecimenState.Hover:
                pseudo.Set(":pointerover", true);
                break;
            case SpecimenState.Pressed:
                pseudo.Set(":pointerover", true);
                pseudo.Set(":pressed", true);
                break;
            case SpecimenState.Focus:
                pseudo.Set(":focus", true);
                pseudo.Set(":focus-visible", true);
                pseudo.Set(":focus-within", true);
                break;
            case SpecimenState.Disabled:
                target.IsEnabled = false;
                break;
        }
    }

    /// <summary>
    /// Builds the matrix: one row per specimen, one column per state. Cells take no input, so the forced
    /// states stay put while the pointer moves over them; the live samples next to it show real interaction.
    /// </summary>
    public static Control StateMatrix(out IReadOnlyList<StateCell> cells)
    {
        var list = new List<StateCell>();
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        foreach (var _ in States) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        var row = 0;
        AddRow(grid, row++, null, [.. States.Select(s => Caption(s.ToString()))]);
        string? group = null;
        foreach (var specimen in Specimens)
        {
            if (specimen.Group != group)
            {
                group = specimen.Group;
                var header = Text(group, "section");
                header.Margin = new Thickness(0, row == 1 ? 0 : 12, 0, 2);
                AddRow(grid, row++, header, []);
            }
            var stateCells = new List<Control>();
            foreach (var state in States)
            {
                var sample = specimen.Build();
                var target = specimen.Target?.Invoke(sample) ?? sample;
                Force(target, state);
                var cell = new Border { Child = sample, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
                list.Add(new StateCell(specimen, state, cell, target));
                stateCells.Add(cell);
            }
            var name = Text(specimen.Name, "mono");
            name.VerticalAlignment = VerticalAlignment.Center;
            name.FontSize = 12;
            AddRow(grid, row++, name, stateCells);
        }
        cells = list;
        return grid;
    }

    /// <summary>The live page: the same specimens, interactive, plus typography, surfaces, settings rows and a toolbar.</summary>
    public static Control Samples()
    {
        var page = new StackPanel { Spacing = 18 };
        foreach (var group in Specimens.GroupBy(s => s.Group))
            page.Children.Add(Section(group.Key, [.. group.Select(s => s.Build())]));

        page.Children.Add(Section("Typography",
            Text("Dialog title", "dialogTitle"), Text("Section header", "section"), Text("Panel title", "panelTitle"), Text("Body text"),
            Text("Caption text", "caption"), Text("Faint text", "faint"), Text("Form label", "label"),
            Text("Hint under a field", "hint"), Text("mono: key.path.value", "mono")));

        page.Children.Add(Section("Surfaces and badges",
            new Border { Classes = { "card" }, Width = 160, Child = Text("Card") },
            new Border { Classes = { "cardFrame" }, Width = 160, Child = Text("Card frame") },
            new Border { Classes = { "shellSurface" }, Width = 160, Height = 48, Padding = new Thickness(10), Child = Text("Shell surface") },
            new Border { Classes = { "badge" }, Child = Text("12") },
            new Border { Classes = { "langBadge" }, Child = Text("EN") },
            new Border { Classes = { "langBadge", "primary" }, Child = Text("DE") },
            Dot(), Dot("good"), Dot("warn"), Dot("bad"),
            new ProgressBar { Classes = { "meter" }, Value = 60, Width = 160 }));

        var toolbar = new Border
        {
            Classes = { "toolbar" },
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    Icon(new Button { Classes = { "icon" } }, FASymbol.Filter),
                    Icon(new ToggleButton { Classes = { "icon" }, IsChecked = true }, FASymbol.Pin),
                    new Rectangle { Classes = { "toolbarSeparator" } },
                    new TextBox { PlaceholderText = "Filter keys", Width = 200 },
                },
            },
        };
        page.Children.Add(Section("Toolbar", toolbar));

        var group2 = new SettingsGroup
        {
            Header = "Settings group",
            Footer = "Footer text explains the group.",
            Width = 520,
            Content = new StackPanel
            {
                Children =
                {
                    new SettingsRow { Title = "Switch row", Description = "With a description", Content = new ToggleSwitch { Classes = { "settingsToggle" }, IsChecked = true } },
                    new SettingsRow { Title = "Combo row", Content = new ComboBox { ItemsSource = new[] { "Option" }, SelectedIndex = 0 } },
                    new SettingsRow { Title = "Swatches", Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Button { Classes = { "swatch" } }, new Border { Classes = { "colorChip" } } } } },
                },
            },
        };
        page.Children.Add(Section("Settings", group2));

        page.Children.Add(Section("Dialog footer",
            new Border
            {
                Classes = { "dialogFooter" },
                Width = 520,
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { new Button { Content = "Cancel" }, new Button { Content = "Save", Classes = { "accent" } } },
                },
            }));
        return page;
    }

    private static void AddRow(Grid grid, int row, Control? label, IReadOnlyList<Control> cells)
    {
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        if (label != null)
        {
            Grid.SetRow(label, row);
            Grid.SetColumnSpan(label, cells.Count == 0 ? States.Count + 1 : 1);
            grid.Children.Add(label);
        }
        for (var i = 0; i < cells.Count; i++)
        {
            Grid.SetRow(cells[i], row);
            Grid.SetColumn(cells[i], i + 1);
            grid.Children.Add(cells[i]);
        }
    }

    private static Control Section(string title, params Control[] items)
    {
        var wrap = new WrapPanel { ItemSpacing = 10, LineSpacing = 10 };
        foreach (var item in items)
        {
            item.VerticalAlignment = VerticalAlignment.Center;
            wrap.Children.Add(item);
        }
        return new StackPanel { Spacing = 6, Children = { Text(title, "section"), wrap } };
    }

    private static TextBlock Caption(string text) => Text(text, "caption");

    private static TextBlock Text(string text, params string[] classes)
    {
        var block = new TextBlock { Text = text };
        block.Classes.AddRange(classes);
        return block;
    }

    private static T Icon<T>(T button, FASymbol symbol) where T : ContentControl
    {
        button.Content = new FASymbolIcon { Symbol = symbol };
        ToolTip.SetTip(button, symbol.ToString());
        return button;
    }

    private static ListBox List(string classes, string text, bool selected = false)
    {
        var item = new ListBoxItem { Content = text, IsSelected = selected };
        var list = new ListBox { Classes = { classes }, Width = 200, Items = { item } };
        return list;
    }

    private static Control Item(Control list) => (Control)((ListBox)list).Items[0]!;

    private static Ellipse Dot(string? state = null)
    {
        var dot = new Ellipse { Classes = { "statusDot" } };
        if (state != null) dot.Classes.Add(state);
        return dot;
    }
}
