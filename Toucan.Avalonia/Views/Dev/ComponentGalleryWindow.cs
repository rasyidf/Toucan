using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Styling;
using Toucan.Avalonia.Services;

namespace Toucan.Avalonia.Views.Dev;

/// <summary>
/// Developer window that shows every shared component class in each interaction state, in light or dark and with
/// any palette and accent preset, with an optional overlay that outlines hit targets smaller than <see cref="HitTargets.MinimumSize"/>.
/// Opened with <c>Toucan --gallery</c>, or from the command palette when developer tools are on.
/// Theme, palette and accent changes apply to the whole app while the window is open and are undone when it closes.
/// </summary>
public sealed class ComponentGalleryWindow : Window
{
    private readonly ThemeVariant? _previousVariant;
    private readonly Action? _restoreScheme;
    private readonly List<HitTargetOverlay> _overlays = [];
    private readonly List<Button> _variantButtons = [];

    /// <param name="restoreScheme">Re-applies the user's color scheme when the window closes; null leaves the palette and accent as the gallery set them.</param>
    public ComponentGalleryWindow(Action? restoreScheme = null)
    {
        _restoreScheme = restoreScheme;
        _previousVariant = Application.Current?.RequestedThemeVariant;
        Title = "Component gallery";
        Width = 1180;
        Height = 860;
        MinWidth = 720;
        MinHeight = 480;
        MacWindowCorners.Attach(this);
        this.Bind(BackgroundProperty, this.GetResourceObservable("ChromeBackgroundBrush"));

        var hitTargets = new ToggleButton { Content = "Hit targets", Classes = { "settingsAction" } };
        hitTargets.IsCheckedChanged += (_, _) => _overlays.ForEach(o => o.IsVisible = hitTargets.IsChecked == true);

        var accent = new ComboBox { ItemsSource = ColorSchemeService.Presets.Select(p => p.Name).ToList(), Width = 140, PlaceholderText = "Accent" };
        accent.SelectionChanged += (_, _) =>
        {
            if (accent.SelectedItem is string name) ColorSchemeService.Apply(ColorSchemeService.ActivePalette, name, null, null);
        };
        // A palette comes with its own accent, as it does in Settings.
        var palette = new ComboBox { ItemsSource = ColorSchemeService.Palettes.Select(p => p.Name).ToList(), Width = 140, PlaceholderText = "Palette" };
        palette.SelectionChanged += (_, _) =>
        {
            if (palette.SelectedItem is not string name) return;
            ColorSchemeService.Apply(name, name, null, null);
            accent.SelectedItem = ColorSchemeService.PresetNamed(name)?.Name;
        };

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 12) };
        bar.Children.Add(VariantButton("Light", ThemeVariant.Light));
        bar.Children.Add(VariantButton("Dark", ThemeVariant.Dark));
        bar.Children.Add(VariantButton("System", ThemeVariant.Default));
        bar.Children.Add(palette);
        bar.Children.Add(accent);
        bar.Children.Add(hitTargets);
        bar.Children.Add(new TextBlock
        {
            Classes = { "caption" },
            VerticalAlignment = VerticalAlignment.Center,
            Text = $"Red outlines are targets under {HitTargets.MinimumSize:0}×{HitTargets.MinimumSize:0}; dashed ones are exempt (inline links, spin buttons).",
        });
        UpdateVariantButtons();

        var tabs = new TabControl { Margin = new Thickness(8, 0) };
        tabs.Items.Add(new TabItem { Header = "States", Content = Page(ComponentGallery.StateMatrix(out _)) });
        tabs.Items.Add(new TabItem { Header = "Live samples", Content = Page(ComponentGallery.Samples()) });

        var root = new DockPanel();
        var top = new Border { Child = bar, BorderThickness = new Thickness(0, 0, 0, 1) };
        top.Bind(Border.BorderBrushProperty, this.GetResourceObservable("SubtleBorderBrush"));
        // Leave room for the macOS traffic lights and the Windows caption buttons above the toolbar.
        if (PlatformService.IsMacOS) top.Padding = new Thickness(0, 20, 0, 0);
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(tabs);
        Content = root;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (Application.Current is { } app) app.RequestedThemeVariant = _previousVariant;
        _restoreScheme?.Invoke();
        base.OnClosed(e);
    }

    private Control Page(Control content)
    {
        var overlay = new HitTargetOverlay { Target = content, IsVisible = false };
        _overlays.Add(overlay);
        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Panel { Margin = new Thickness(16), Children = { content, overlay } },
        };
    }

    private Button VariantButton(string label, ThemeVariant variant)
    {
        var button = new Button { Content = label, Classes = { "segment" }, Tag = variant };
        button.Click += (_, _) =>
        {
            if (Application.Current is { } app) app.RequestedThemeVariant = variant;
            UpdateVariantButtons();
        };
        _variantButtons.Add(button);
        return button;
    }

    private void UpdateVariantButtons()
    {
        var current = Application.Current?.RequestedThemeVariant ?? ThemeVariant.Default;
        foreach (var b in _variantButtons) b.Classes.Set("active", Equals(b.Tag, current));
    }
}
