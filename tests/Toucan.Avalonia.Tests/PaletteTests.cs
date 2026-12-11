using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.ViewModels;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// The named palettes (Toucan, One, Solarized): swapping them restyles the app's brushes and FluentAvalonia's controls,
/// user edits stay with their palette, Settings previews a palette live, and every palette keeps text readable.
/// </summary>
public sealed class PaletteTests
{
    public static TheoryData<string, string> PaletteVariants()
    {
        var data = new TheoryData<string, string>();
        foreach (var p in ColorSchemeService.Palettes) { data.Add(p.Name, "Light"); data.Add(p.Name, "Dark"); }
        return data;
    }

    private static ThemeVariant Variant(string name) => name == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;

    private static ResourceDictionary File(string palette, string variant) =>
        (ResourceDictionary)AvaloniaXamlLoader.Load(ColorSchemeService.PaletteNamed(palette).Source(Variant(variant)));

    private static Color Resolve(string key, ThemeVariant variant)
    {
        Assert.True(Application.Current!.TryGetResource(key, variant, out var value), key);
        return value switch { ISolidColorBrush b => b.Color, Color c => c, _ => throw new InvalidOperationException(key) };
    }

    private static void Reset()
    {
        ColorSchemeService.Apply(ColorSchemeService.DefaultPalette, "Toucan", null, null);
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    [AvaloniaTheory]
    [MemberData(nameof(PaletteVariants))]
    public void ApplyingAPaletteSwapsTheAppBrushes(string palette, string variant)
    {
        try
        {
            ColorSchemeService.Apply(palette, palette, null, null);
            var colors = File(palette, variant);
            foreach (var key in new[] { "ChromeBackgroundBrush", "EditorBackgroundBrush", "CardBorderBrush", "FaintTextBrush", "BadBrush", "SettingsCardBackgroundBrush" })
                Assert.Equal(((ISolidColorBrush)colors[key]!).Color, Resolve(key, Variant(variant)));
            Assert.Equal(palette, ColorSchemeService.ActivePalette);
        }
        finally { Reset(); }
    }

    [AvaloniaTheory]
    [InlineData("One", "Dark")]
    [InlineData("Solarized", "Dark")]
    [InlineData("Solarized", "Light")]
    public void FluentControlsTakeThePaletteColors(string palette, string variant)
    {
        var theme = Variant(variant);
        var original = Resolve("ButtonBackground", theme);
        var text = (Color)File(palette, variant)["FluentForeground"]!;
        var window = new Window { Content = new Button { Content = "Button" } };
        try
        {
            Application.Current!.RequestedThemeVariant = theme;
            ColorSchemeService.Apply(palette, palette, null, null);
            window.Show();
            var presenter = ((Button)window.Content).GetVisualDescendants().OfType<ContentPresenter>().First();

            // Text takes the palette's foreground; translucent fills keep Fluent's opacity under the new tint.
            Assert.Equal(Color.FromArgb(Resolve("TextFillColorPrimary", theme).A, text.R, text.G, text.B), ((ISolidColorBrush)presenter.Foreground!).Color);
            Assert.Equal(original.A, ((ISolidColorBrush)presenter.Background!).Color.A);
            Assert.Equal(Resolve("TextFillColorPrimaryBrush", theme), ((ISolidColorBrush)window.Foreground!).Color);

            // Switching back while the window is open repaints it (live preview); skip the button's brush animation.
            presenter.Transitions = null;
            ColorSchemeService.Apply(ColorSchemeService.DefaultPalette, "Toucan", null, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(original, ((ISolidColorBrush)presenter.Background!).Color);
        }
        finally
        {
            window.Close();
            Reset();
        }
    }

    [AvaloniaFact]
    public void TheToucanPaletteLeavesFluentAlone()
    {
        var toucan = File(ColorSchemeService.DefaultPalette, "Dark");
        Assert.Empty(ColorSchemeService.Retint(toucan, [new ResourceDictionary { ["TextFillColorPrimary"] = Colors.White }]));
    }

    [Fact]
    public void RetintKeepsAlphaAndLeavesOtherColorsAlone()
    {
        var palette = new ResourceDictionary { ["FluentForeground"] = Color.Parse("#ABB2BF") };
        var fluent = new ResourceDictionary
        {
            ["TextFillColorPrimary"] = Colors.White,
            ["TextFillColorSecondary"] = Color.Parse("#C5FFFFFF"),
            ["ControlFillBrush"] = new SolidColorBrush(Color.Parse("#0FFFFFFF")),
            ["AccentBrush"] = new SolidColorBrush(Color.Parse("#FF00C4D9")),
            ["Clear"] = new SolidColorBrush(Colors.Transparent),
        };
        var result = ColorSchemeService.Retint(palette, [fluent]);
        Assert.Equal(Color.Parse("#C5ABB2BF"), (Color)result["TextFillColorSecondary"]!);
        Assert.Equal(Color.Parse("#0FABB2BF"), ((ISolidColorBrush)result["ControlFillBrush"]!).Color);
        Assert.False(result.ContainsKey("AccentBrush"));
        Assert.False(result.ContainsKey("Clear"));
    }

    [Fact]
    public void EditsAreKeptPerPalette()
    {
        Assert.Equal("Dark:CardBackgroundBrush", ColorSchemeService.OverrideKey("Toucan", ThemeVariant.Dark, "CardBackgroundBrush"));
        Assert.Equal("Solarized:Light:CardBackgroundBrush", ColorSchemeService.OverrideKey("solarized", ThemeVariant.Light, "CardBackgroundBrush"));
        Assert.Equal("Light:CardBackgroundBrush", ColorSchemeService.OverrideKey("no such palette", ThemeVariant.Light, "CardBackgroundBrush"));
    }

    [AvaloniaFact]
    public void AnEditAppliesOnlyToItsOwnPalette()
    {
        var edits = new Dictionary<string, string> { ["Dark:CardBackgroundBrush"] = "#112233", ["One:Dark:CardBackgroundBrush"] = "#445566" };
        try
        {
            ColorSchemeService.Apply("Solarized", "Solarized", null, edits);
            Assert.Equal(ColorSchemeService.DefaultColor("Solarized", ThemeVariant.Dark, "CardBackgroundBrush"), Resolve("CardBackgroundBrush", ThemeVariant.Dark));
            ColorSchemeService.Apply("One", "One", null, edits);
            Assert.Equal(Color.Parse("#445566"), Resolve("CardBackgroundBrush", ThemeVariant.Dark));
            ColorSchemeService.Apply("Toucan", "Toucan", null, edits);
            Assert.Equal(Color.Parse("#112233"), Resolve("CardBackgroundBrush", ThemeVariant.Dark));
        }
        finally { Reset(); }
    }

    [AvaloniaFact]
    public void SettingsPreviewsAPaletteWithItsAccentAndCancelRestores()
    {
        using var host = new TestHost();
        var vm = host.Services.GetRequiredService<OptionsViewModel>();
        try
        {
            vm.EditingVariant = "Dark";
            vm.Palette = "Solarized";

            Assert.Equal("Solarized", vm.ColorScheme);
            Assert.Equal("#268BD2", vm.AccentHex);
            Assert.Equal("Solarized", ColorSchemeService.ActivePalette);
            var card = vm.SchemeColorItems.First(i => i.StorageKey == "Solarized:Dark:CardBackgroundBrush");
            Assert.Equal(ColorSchemeService.Hex(ColorSchemeService.DefaultColor("Solarized", ThemeVariant.Dark, "CardBackgroundBrush")), card.DefaultHex);

            vm.ResetColorSchemeCommand.Execute(null);
            Assert.Equal(ColorSchemeService.DefaultPalette, vm.Palette);
            Assert.Equal("Toucan", ColorSchemeService.ActivePalette);

            vm.Palette = "One";
            vm.RevertSchemePreview();
            Assert.Equal(ColorSchemeService.DefaultPalette, ColorSchemeService.ActivePalette);
        }
        finally { Reset(); }
    }

    /// <summary>WCAG contrast: body text 4.5:1 on the window and cards, secondary text 3:1 on cards.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(PaletteVariants))]
    public void TextStaysReadable(string palette, string variant)
    {
        var colors = File(palette, variant);
        Color Brush(string key) => ((ISolidColorBrush)colors[key]!).Color;
        var text = colors.TryGetValue("FluentForeground", out var fg) && fg is Color c ? c : variant == "Dark" ? Colors.White : Color.Parse("#1B1B1B");

        Assert.True(Contrast(text, Brush("ChromeBackgroundBrush")) >= 4.5, $"text on window {Contrast(text, Brush("ChromeBackgroundBrush")):0.0}");
        Assert.True(Contrast(text, Brush("CardBackgroundBrush")) >= 4.5, $"text on card {Contrast(text, Brush("CardBackgroundBrush")):0.0}");
        Assert.True(Contrast(Brush("MutedTextBrush"), Brush("CardBackgroundBrush")) >= 3, $"muted on card {Contrast(Brush("MutedTextBrush"), Brush("CardBackgroundBrush")):0.0}");
    }

    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte v) { var s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
