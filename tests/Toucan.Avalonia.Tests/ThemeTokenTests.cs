using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Toucan.Avalonia.Views.Components;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// Guards the theme layer in Styles/: tokens in Theme/, component rules in Components/.
/// Components and views reference tokens instead of raw sizes and colors, every referenced
/// key resolves in both palettes, and each module loads on its own.
/// </summary>
public partial class ThemeTokenTests
{
    private const string Toucan = "avares://Toucan/";

    /// <summary>Style modules in AppStyles.axaml order: later modules win, Screens stays last.</summary>
    private static readonly string[] ModuleOrder =
    [
        "Typography", "Buttons", "Shell", "Editor", "Dialogs", "Settings", "Inputs",
        "ProjectTiles", "Panels", "Toolbars", "Overlays", "States", "Screens",
    ];

    public static TheoryData<string> Modules => new(ModuleOrder);

    private static string AvaloniaProjectDir([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "Toucan.Avalonia"));

    private static IEnumerable<string> ThemedFiles()
    {
        var dir = AvaloniaProjectDir();
        return Directory.EnumerateFiles(Path.Combine(dir, "Views"), "*.axaml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(dir, "Styles", "Components"), "*.axaml"));
    }

    private static string Relative(string file) => Path.GetRelativePath(AvaloniaProjectDir(), file);

    [AvaloniaTheory]
    [MemberData(nameof(Modules))]
    public void ModuleLoadsOnItsOwn(string module)
    {
        var include = new StyleInclude(new Uri(Toucan)) { Source = new Uri($"{Toucan}Styles/Components/{module}.axaml") };
        var styles = Assert.IsAssignableFrom<Styles>(include.Loaded);
        Assert.NotEmpty(styles);
    }

    [Fact]
    public void AppStylesIncludesEveryModuleInOrder()
    {
        var dir = AvaloniaProjectDir();
        var entry = File.ReadAllText(Path.Combine(dir, "Styles", "AppStyles.axaml"));
        var included = IncludeSource().Matches(entry).Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(ModuleOrder, included);
        var onDisk = Directory.EnumerateFiles(Path.Combine(dir, "Styles", "Components"), "*.axaml")
            .Select(Path.GetFileNameWithoutExtension).Order();
        Assert.Equal(included.Order(), onDisk);
    }

    /// <summary>Every palette variant sets the same brushes as Toucan's own, plus only the Fluent neutrals the service knows.</summary>
    [AvaloniaFact]
    public void PalettesDefineTheSameKeys()
    {
        static ResourceDictionary Load(string file) => (ResourceDictionary)AvaloniaXamlLoader.Load(new Uri($"{Toucan}Styles/Theme/Palettes/{file}.axaml"));
        static IEnumerable<string> Brushes(ResourceDictionary d) => d.Keys.Cast<string>().Where(k => d[k] is ISolidColorBrush).Order();
        var expected = Brushes(Load("Toucan.Light")).ToList();
        var neutrals = Services.ColorSchemeService.FluentNeutrals.Select(n => n.Palette).ToHashSet();
        foreach (var palette in Services.ColorSchemeService.Palettes)
            foreach (var variant in new[] { "Light", "Dark" })
            {
                var dict = Load($"{palette.Name}.{variant}");
                Assert.Equal(expected, Brushes(dict));
                Assert.All(dict.Keys.Cast<string>().Where(k => dict[k] is not ISolidColorBrush), k => Assert.Contains(k, neutrals));
            }
    }

    [Fact]
    public void EveryPaletteFileIsListed()
    {
        var onDisk = Directory.EnumerateFiles(Path.Combine(AvaloniaProjectDir(), "Styles", "Theme", "Palettes"), "*.axaml")
            .Select(Path.GetFileNameWithoutExtension).Order();
        var listed = Services.ColorSchemeService.Palettes.SelectMany(p => new[] { $"{p.Name}.Dark", $"{p.Name}.Light" }).Order();
        Assert.Equal(listed, onDisk);
    }

    [AvaloniaFact]
    public void ScalesGrowStepByStep()
    {
        static double Radius(string key) => ((CornerRadius)Resource(key, ThemeVariant.Light)).TopLeft;
        static double Size(string key) => (double)Resource(key, ThemeVariant.Light);
        AssertAscending(["RadiusXs", "RadiusSm", "RadiusMd", "RadiusLg", "RadiusXl", "RadiusXxl", "RadiusRound"], Radius);
        AssertAscending(["FontSizeXxs", "FontSizeXs", "FontSizeSm", "FontSizeMd", "FontSizeLg", "FontSizeXl", "FontSizeH4", "FontSizeH3", "FontSizeH2", "FontSizeH1"], Size);
        AssertAscending(["IconSizeXxs", "IconSizeXs", "IconSizeSm", "IconSizeMd", "IconSizeLg", "IconSizeXl", "IconSizeXxl", "IconSizeDisplaySm", "IconSizeDisplayMd", "IconSizeDisplayLg"], Size);
        AssertAscending(["SpaceXxs", "SpaceXs", "SpaceSm", "SpaceMd", "SpaceLg", "SpaceXl", "SpaceXxl"], Size);
        AssertAscending(["ControlHeightXs", "ControlHeightSm", "ControlHeightMd", "ControlHeightLg"], Size);

        static void AssertAscending(string[] keys, Func<string, double> value)
        {
            for (var i = 1; i < keys.Length; i++)
                Assert.True(value(keys[i - 1]) < value(keys[i]), $"{keys[i - 1]} should be smaller than {keys[i]}");
        }
    }

    [AvaloniaFact]
    public void ComponentTokensAliasScaleSteps()
    {
        Assert.Equal(Resource("RadiusMd", ThemeVariant.Light), Resource("SettingsCardRadius", ThemeVariant.Light));
        Assert.Equal(Resource("ControlHeightLg", ThemeVariant.Light), Resource("SettingsRowCompactMinHeight", ThemeVariant.Light));
        Assert.Equal(Resource("ControlHeightXs", ThemeVariant.Light), Resource("SettingsHeaderHeight", ThemeVariant.Light));
    }

    /// <summary>Every {DynamicResource}/{StaticResource} key in views and modules exists in Light and in Dark.</summary>
    [AvaloniaFact]
    public void EveryReferencedKeyResolvesInBothThemes()
    {
        var dir = AvaloniaProjectDir();
        var all = Directory.EnumerateFiles(dir, "*.axaml", SearchOption.AllDirectories).ToList();
        // Keys a view declares for itself (x:Key in its own Resources) resolve locally, not through the app.
        var local = all.SelectMany(f => LocalKey().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).ToHashSet();
        var missing = new List<string>();
        foreach (var file in all.Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Theme{Path.DirectorySeparatorChar}")))
        {
            foreach (var key in ResourceReference().Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value).Distinct())
            {
                if (local.Contains(key)) continue;
                foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
                    if (!global::Avalonia.Application.Current!.TryGetResource(key, variant, out _))
                        missing.Add($"{Relative(file)}: {key} ({variant})");
            }
        }
        Assert.Empty(missing);
    }

    /// <summary>Raw radii, font sizes and colors belong in Theme/, not in components or views.</summary>
    [Fact]
    public void ComponentsAndViewsUseTokensForThemeValues()
    {
        var offenders = new List<string>();
        foreach (var file in ThemedFiles())
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
                foreach (Match m in RawThemeValue().Matches(lines[i]))
                    offenders.Add($"{Relative(file)}:{i + 1}: {m.Value.Trim()}");
        }
        Assert.Empty(offenders);
    }

    /// <summary>Views keep no style blocks: rules belong in a module (Screens.axaml for one view).</summary>
    [Fact]
    public void ViewsDeclareNoStyleBlocks()
    {
        // These blocks only bind items to their view model (TreeViewItem.IsExpanded); they carry no visuals.
        string[] dataBindingOnly = ["ExplorerPanel.axaml"];
        var offenders = Directory.EnumerateFiles(Path.Combine(AvaloniaProjectDir(), "Views"), "*.axaml", SearchOption.AllDirectories)
            .Where(f => !dataBindingOnly.Contains(Path.GetFileName(f)) && StyleBlock().IsMatch(File.ReadAllText(f)))
            .Select(Relative);
        Assert.Empty(offenders);
    }

    [AvaloniaFact]
    public void CardsAndTextFollowTheScale()
    {
        var card = new Border { Classes = { "card" } };
        var caption = new TextBlock { Classes = { "caption" } };
        var title = new TextBlock { Classes = { "dialogTitle" } };
        var group = new SettingsGroup { Header = "Group", Content = new TextBlock { Text = "Row" } };
        var window = new Window { Content = new StackPanel { Children = { card, caption, title, group } } };
        window.Show();
        try
        {
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(Resource("RadiusLg", ThemeVariant.Light), card.CornerRadius);
            Assert.Equal(Resource("FontSizeXs", ThemeVariant.Light), caption.FontSize);
            Assert.Equal(Resource("FontSizeH3", ThemeVariant.Light), title.FontSize);
            Assert.Equal(Resource("RadiusMd", ThemeVariant.Light), group.CornerRadius);
        }
        finally { window.Close(); }
    }

    /// <summary>Lists mark selection with Toucan's fills and borders; Fluent's left pill stays hidden, selected or not.</summary>
    [AvaloniaFact]
    public void ListSelectionHidesTheFluentPill()
    {
        var list = new ListBox { ItemsSource = new[] { "a", "b" }, SelectedIndex = 0 };
        var window = new Window { Width = 300, Height = 200, Content = list };
        window.Show();
        try
        {
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            var pills = list.GetVisualDescendants().OfType<global::Avalonia.Controls.Shapes.Rectangle>().Where(r => r.Name == "SelectionIndicator").ToList();
            Assert.NotEmpty(pills);
            Assert.All(pills, pill => Assert.False(pill.IsVisible));
        }
        finally { window.Close(); }
    }

    /// <summary>Overriding one scale step at app scope restyles every component that uses it, like a Mantine theme override.</summary>
    [AvaloniaFact]
    public void OverridingAScaleStepRestylesComponents()
    {
        var app = global::Avalonia.Application.Current!;
        var card = new Border { Classes = { "card" } };
        var badge = new Border { Classes = { "langBadge" }, Child = new TextBlock { Text = "en" } };
        var window = new Window { Content = new StackPanel { Children = { card, badge } } };
        window.Show();
        try
        {
            app.Resources["RadiusLg"] = new CornerRadius(20);
            app.Resources["FontSizeXs"] = 14d;
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.Equal(new CornerRadius(20), card.CornerRadius);
            Assert.Equal(14d, ((TextBlock)badge.Child!).FontSize);
        }
        finally
        {
            app.Resources.Remove("RadiusLg");
            app.Resources.Remove("FontSizeXs");
            window.Close();
        }
        Assert.Equal(new CornerRadius(10), (CornerRadius)Resource("RadiusLg", ThemeVariant.Light));
    }

    private static object Resource(string key, ThemeVariant variant)
    {
        Assert.True(global::Avalonia.Application.Current!.TryGetResource(key, variant, out var value), $"{key} is not defined");
        return value!;
    }

    [GeneratedRegex(@"<StyleInclude Source=""avares://Toucan/Styles/Components/(\w+)\.axaml""")]
    private static partial Regex IncludeSource();

    [GeneratedRegex(@"\{(?:Dynamic|Static)Resource (?:ResourceKey=)?(\w+)\}")]
    private static partial Regex ResourceReference();

    [GeneratedRegex(@"<[\w:]+\.Styles>")]
    private static partial Regex StyleBlock();

    [GeneratedRegex(@"x:Key=""(\w+)""")]
    private static partial Regex LocalKey();

    // A uniform non-zero radius, a numeric font size, a hex color or a named white/black, as an attribute or a setter value.
    [GeneratedRegex(@"(?:\sCornerRadius=""[1-9]\d*""|\sFontSize=""\d|Property=""CornerRadius"" Value=""[1-9]\d*""|Property=""FontSize"" Value=""\d|=""#[0-9A-Fa-f]{3,8}""|Value=""#[0-9A-Fa-f]{3,8}""|(?:Foreground|Background|Fill|Stroke)=""(?:White|Black)""|Value=""(?:White|Black)""|FontFamily=""Menlo|Value=""Menlo)")]
    private static partial Regex RawThemeValue();
}
