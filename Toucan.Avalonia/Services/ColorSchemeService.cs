using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using FluentAvalonia.Styling;
using Toucan.Core.Options;

namespace Toucan.Avalonia.Services;

/// <summary>A named accent color the user can pick as a starting point.</summary>
public sealed record ColorSchemePreset(string Name, string Accent)
{
    public IBrush Swatch { get; } = new global::Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.Parse(Accent));
}

/// <summary>
/// A family of app colors with a light and a dark variant, loaded from
/// <c>Styles/Theme/Palettes/&lt;Name&gt;.Light.axaml</c> and <c>&lt;Name&gt;.Dark.axaml</c>.
/// </summary>
/// <param name="Name">The palette's name, which is also its file name and its accent preset.</param>
/// <param name="Description">What the palette is, for the Settings picker.</param>
public sealed record ColorPalette(string Name, string Description)
{
    /// <summary>The resource file for one variant.</summary>
    public Uri Source(ThemeVariant variant) => new($"avares://Toucan/Styles/Theme/Palettes/{Name}.{ColorSchemeService.VariantName(variant)}.axaml");
}

/// <summary>One editable theme color: the resource key and a label for the editor.</summary>
public sealed record SchemeToken(string Key, string Label);

/// <summary>
/// Applies the user's color scheme: the palette, the accent color (through FluentAvalonia) and overrides for the app's own theme brushes.
/// Each variant dictionary in App.axaml merges the active palette first and the FluentAvalonia retint second; both are swapped whole,
/// so a change re-resolves resources once. The palette files are never written to, so they are always the "reset" target.
/// </summary>
public static class ColorSchemeService
{
    public const string Custom = "Custom";
    public const string DefaultPalette = "Toucan";

    public static IReadOnlyList<ColorPalette> Palettes { get; } =
    [
        new(DefaultPalette, "Toucan's own colors"),
        new("One", "One Light and One Dark, from the Atom editor"),
        new("Solarized", "Solarized Light and Solarized Dark"),
    ];

    /// <summary>Accent presets. A palette's own accent has the palette's name, so picking a palette picks it too.</summary>
    public static IReadOnlyList<ColorSchemePreset> Presets { get; } =
    [
        new("Toucan", "#0097A7"), new("Ocean", "#2F6FDB"), new("Forest", "#2E8B57"), new("Sunset", "#D9822B"),
        new("Rose", "#D6336C"), new("Violet", "#7C4DFF"), new("Graphite", "#607D8B"),
        new("One", "#2C6AE8"), new("Solarized", "#268BD2"),
    ];

    /// <summary>Preset names plus "Custom", for the picker.</summary>
    public static IReadOnlyList<string> SchemeNames { get; } = [.. Presets.Select(p => p.Name), Custom];

    public static IReadOnlyList<SchemeToken> Tokens { get; } =
    [
        new("ChromeBackgroundBrush", "Window background"),
        new("EditorBackgroundBrush", "Editor and sidebar background"),
        new("CardBackgroundBrush", "Card background"),
        new("CardBorderBrush", "Card border"),
        new("MutedTextBrush", "Secondary text"),
        new("GoodBrush", "Success"),
        new("WarnBrush", "Warning"),
        new("BadBrush", "Error"),
        new("InfoBrush", "Info"),
    ];

    /// <summary>
    /// FluentAvalonia's neutral colors and the palette key that replaces each one. Fluent derives nearly every control brush from
    /// these, so retinting every brush that shares one's RGB (keeping that brush's alpha) reskins buttons, inputs, menus and dialogs.
    /// Earlier rows win when two neutrals have the same RGB.
    /// </summary>
    public static IReadOnlyList<(string Fluent, string Palette)> FluentNeutrals { get; } =
    [
        ("TextFillColorPrimary", "FluentForeground"),
        ("SolidBackgroundFillColorBase", "FluentBackgroundBase"),
        ("SolidBackgroundFillColorSecondary", "FluentBackgroundSecondary"),
        ("SolidBackgroundFillColorTertiary", "FluentBackgroundTertiary"),
        ("SolidBackgroundFillColorQuarternary", "FluentBackgroundQuarternary"),
        ("ControlSolidFillColorDefault", "FluentControlSolid"),
        ("ControlFillColorInputActive", "FluentInputActive"),
    ];

    /// <summary>Brushes that mirror an editable one (the Settings* tokens are separate resources with the same colors).</summary>
    private static readonly Dictionary<string, string[]> s_aliases = new()
    {
        ["CardBackgroundBrush"] = ["SettingsCardBackgroundBrush"],
        ["CardBorderBrush"] = ["SettingsCardBorderBrush"],
        ["MutedTextBrush"] = ["SettingsHeaderForegroundBrush"],
    };

    private static readonly ThemeVariant[] s_variants = [ThemeVariant.Light, ThemeVariant.Dark];
    private static readonly Dictionary<(string Palette, ThemeVariant Variant), ResourceDictionary> s_loaded = [];
    // A loaded palette joins one application's resources, so the cache belongs to that application (tests start a new one each time).
    private static Application? s_loadedFor;

    /// <summary>The palette the app shows now.</summary>
    public static string ActivePalette { get; private set; } = DefaultPalette;

    public static string VariantName(ThemeVariant variant) => variant == ThemeVariant.Dark ? "Dark" : "Light";

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static ColorSchemePreset? PresetNamed(string? name) => Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The palette with this name, or the Toucan palette for an unknown one.</summary>
    public static ColorPalette PaletteNamed(string? name) =>
        Palettes.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) ?? Palettes[0];

    /// <summary>
    /// Where a user edit is stored in <see cref="AppOptions.SchemeColors"/>: "Dark:CardBackgroundBrush" for the Toucan palette
    /// (the format from before palettes existed) and "Solarized:Dark:CardBackgroundBrush" for the others, so edits stay with their palette.
    /// </summary>
    public static string OverrideKey(string? palette, ThemeVariant variant, string token)
    {
        var name = PaletteNamed(palette).Name;
        return name == DefaultPalette ? $"{VariantName(variant)}:{token}" : $"{name}:{VariantName(variant)}:{token}";
    }

    /// <summary>The color a token has in a palette with no user edits.</summary>
    public static Color DefaultColor(string? palette, ThemeVariant variant, string key) =>
        Load(PaletteNamed(palette), variant) is { } dict && dict.TryGetValue(key, out var value) && value is ISolidColorBrush brush ? brush.Color : Colors.Gray;

    /// <summary>Parses #RGB, #RRGGBB or #AARRGGBB; the result is always opaque.</summary>
    public static bool TryParseColor(string? text, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text) || !Color.TryParse(text.Trim(), out var parsed)) return false;
        color = Color.FromRgb(parsed.R, parsed.G, parsed.B);
        return true;
    }

    public static void Apply(AppOptions options) => Apply(options.Palette, options.ColorScheme, options.AccentColor, options.SchemeColors);

    public static void Apply(string? palette, string? scheme, string? accentHex, IReadOnlyDictionary<string, string>? overrides)
    {
        if (Application.Current is not { } app) return;
        if (!Dispatcher.UIThread.CheckAccess())
        {
            var copy = overrides is null ? null : new Dictionary<string, string>(overrides);
            Dispatcher.UIThread.Post(() => Apply(palette, scheme, accentHex, copy));
            return;
        }
        var active = PaletteNamed(palette);

        var accent = TryParseColor(accentHex, out var custom) ? custom
            : TryParseColor(PresetNamed(scheme)?.Accent ?? Presets[0].Accent, out var preset) ? preset : Colors.Teal;
        var fluent = app.Styles.OfType<FluentAvaloniaTheme>().FirstOrDefault();
        if (fluent is not null) fluent.CustomAccentColor = accent;

        foreach (var variant in s_variants)
        {
            if (!app.Resources.ThemeDictionaries.TryGetValue(variant, out var provider) || provider is not ResourceDictionary dict) continue;
            if (Load(active, variant) is not { } colors) continue;
            if (dict.MergedDictionaries.Count < 2 || !ReferenceEquals(dict.MergedDictionaries[0], colors))
            {
                // Detach the old entries before adding: App.axaml's ResourceInclude still owns the compiled Toucan dictionary,
                // and the list's indexer would attach the new one first.
                while (dict.MergedDictionaries.Count > 0) dict.MergedDictionaries.RemoveAt(dict.MergedDictionaries.Count - 1);
                dict.MergedDictionaries.Add(colors);
                dict.MergedDictionaries.Add(Retint(colors, fluent is null ? [] : FluentVariant(fluent, variant)));
            }

            foreach (var token in Tokens)
            {
                if (!colors.TryGetValue(token.Key, out var value) || value is not ISolidColorBrush original) continue; // never paint a color we could not read
                var color = overrides is not null && overrides.TryGetValue(OverrideKey(active.Name, variant, token.Key), out var hex) && TryParseColor(hex, out var edited)
                    ? edited : original.Color;
                Set(dict, token.Key, color);
                if (s_aliases.TryGetValue(token.Key, out var aliases)) foreach (var alias in aliases) Set(dict, alias, color);
            }
            // Selection highlight, and its hovered form, follow the accent.
            var dark = variant == ThemeVariant.Dark;
            Set(dict, "SelectedBackgroundBrush", Color.FromArgb(dark ? (byte)0x33 : (byte)0x1A, accent.R, accent.G, accent.B));
            Set(dict, "SelectedHoverBackgroundBrush", Color.FromArgb(dark ? (byte)0x4D : (byte)0x2E, accent.R, accent.G, accent.B));
        }
        ActivePalette = active.Name;
    }

    /// <summary>
    /// FluentAvalonia brushes and colors recolored for a palette: every one whose RGB matches a neutral the palette replaces
    /// gets the palette's color with its own alpha. Empty for a palette that sets no Fluent colors (Toucan).
    /// </summary>
    public static ResourceDictionary Retint(ResourceDictionary palette, IReadOnlyList<IResourceDictionary> fluent)
    {
        var result = new ResourceDictionary();
        var map = new List<(Color From, Color To)>();
        foreach (var (fluentKey, paletteKey) in FluentNeutrals)
        {
            if (!palette.TryGetValue(paletteKey, out var to) || to is not Color target) continue;
            if (fluent.Select(d => d.TryGetValue(fluentKey, out var v) ? v : null).OfType<Color>().Cast<Color?>().FirstOrDefault() is not { } source) continue;
            if (!map.Exists(m => SameRgb(m.From, source))) map.Add((source, target));
        }
        if (map.Count == 0) return result;

        foreach (var (key, value) in fluent.SelectMany(d => d.Keys.Select(k => (k, d[k]))))
        {
            var color = value switch { ISolidColorBrush b => b.Color, Color c => c, _ => (Color?)null };
            if (color is not { A: > 0 } original) continue;
            var match = map.FindIndex(m => SameRgb(m.From, original));
            if (match < 0) continue;
            var to = map[match].To;
            var tinted = Color.FromArgb(original.A, to.R, to.G, to.B);
            result[key] = value is Color ? tinted : new SolidColorBrush(tinted);
        }
        return result;
    }

    private static bool SameRgb(Color a, Color b) => a.R == b.R && a.G == b.G && a.B == b.B;

    /// <summary>FluentAvalonia's own dictionaries for a variant, spread over its merged dictionaries (its light ones are keyed Default).</summary>
    private static List<IResourceDictionary> FluentVariant(FluentAvaloniaTheme fluent, ThemeVariant variant)
    {
        var found = new List<IResourceDictionary>();
        foreach (var merged in fluent.Resources.MergedDictionaries.OfType<IResourceDictionary>().Prepend(fluent.Resources))
        {
            if (merged.ThemeDictionaries.TryGetValue(variant, out var exact) && exact is IResourceDictionary match) found.Add(match);
            else if (variant == ThemeVariant.Light && merged.ThemeDictionaries.TryGetValue(ThemeVariant.Default, out var light) && light is IResourceDictionary fallback) found.Add(fallback);
        }
        return found;
    }

    private static ResourceDictionary? Load(ColorPalette palette, ThemeVariant variant)
    {
        if (!ReferenceEquals(s_loadedFor, Application.Current))
        {
            s_loaded.Clear();
            s_loadedFor = Application.Current;
            ActivePalette = DefaultPalette;
        }
        if (s_loaded.TryGetValue((palette.Name, variant), out var cached)) return cached;
        try
        {
            var dict = (ResourceDictionary)AvaloniaXamlLoader.Load(palette.Source(variant));
            s_loaded[(palette.Name, variant)] = dict;
            return dict;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidCastException or System.Xml.XmlException)
        {
            System.Diagnostics.Trace.TraceWarning($"Palette {palette.Name} ({VariantName(variant)}) did not load: {ex.Message}");
            return null;
        }
    }

    private static void Set(ResourceDictionary dict, string key, Color color) => dict[key] = new SolidColorBrush(color);
}
