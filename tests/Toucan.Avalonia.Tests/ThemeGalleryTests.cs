using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Toucan.Avalonia.Views.Dev;
using Xunit;

namespace Toucan.Avalonia.Tests;

/// <summary>
/// Renders the component gallery's live samples (Views/Dev/ComponentGallery) in every palette, light and dark,
/// so a theme change can be reviewed on one page instead of across every screen.
/// Always renders; writes 90-theme-gallery.png (Toucan) and 90-theme-gallery-&lt;palette&gt;.png only when
/// TOUCAN_TEST_SCREENSHOTS is set (see docs/visual-review.md).
/// </summary>
public class ThemeGalleryTests
{
    private static readonly string? OutDir = Environment.GetEnvironmentVariable("TOUCAN_TEST_SCREENSHOTS");

    public static TheoryData<string, bool> Palettes()
    {
        var data = new TheoryData<string, bool>();
        foreach (var p in Services.ColorSchemeService.Palettes) { data.Add(p.Name, false); data.Add(p.Name, true); }
        return data;
    }

    [AvaloniaTheory]
    [MemberData(nameof(Palettes))]
    public void GalleryRendersInEveryPalette(string palette, bool dark)
    {
        var app = global::Avalonia.Application.Current!;
        var previous = app.RequestedThemeVariant;
        var window = new Window { Width = 1100, Height = 1900, Content = new ScrollViewer { Content = Gallery() } };
        window.Bind(TemplatedControl.BackgroundProperty, window.GetResourceObservable("ChromeBackgroundBrush"));
        try
        {
            app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            Services.ColorSchemeService.Apply(palette, palette, null, null);
            window.Show();
            for (var i = 0; i < 3; i++)
            {
                window.UpdateLayout();
                global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            }
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            if (!string.IsNullOrEmpty(OutDir))
            {
                var folder = System.IO.Path.Combine(OutDir, dark ? "dark" : "light");
                Directory.CreateDirectory(folder);
                var suffix = palette == Services.ColorSchemeService.DefaultPalette ? "" : "-" + palette.ToLowerInvariant();
                frame.Save(System.IO.Path.Combine(folder, $"90-theme-gallery{suffix}.png"));
            }
        }
        finally
        {
            window.Close();
            Services.ColorSchemeService.Apply(Services.ColorSchemeService.DefaultPalette, "Toucan", null, null);
            app.RequestedThemeVariant = previous;
        }
    }

    private static Control Gallery() => new Border { Padding = new Thickness(24), Child = ComponentGallery.Samples() };
}
