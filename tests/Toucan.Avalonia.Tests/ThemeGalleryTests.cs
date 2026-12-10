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
/// Renders the component gallery's live samples (Views/Dev/ComponentGallery) in light and dark,
/// so a theme change can be reviewed on one page instead of across every screen.
/// Always renders; writes 90-theme-gallery.png only when TOUCAN_TEST_SCREENSHOTS is set (see docs/visual-review.md).
/// </summary>
public class ThemeGalleryTests
{
    private static readonly string? OutDir = Environment.GetEnvironmentVariable("TOUCAN_TEST_SCREENSHOTS");

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void GalleryRendersInBothThemes(bool dark)
    {
        var app = global::Avalonia.Application.Current!;
        var previous = app.RequestedThemeVariant;
        var window = new Window { Width = 1100, Height = 1900, Content = new ScrollViewer { Content = Gallery() } };
        window.Bind(TemplatedControl.BackgroundProperty, window.GetResourceObservable("ChromeBackgroundBrush"));
        try
        {
            app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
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
                frame.Save(System.IO.Path.Combine(folder, "90-theme-gallery.png"));
            }
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previous;
        }
    }

    private static Control Gallery() => new Border { Padding = new Thickness(24), Child = ComponentGallery.Samples() };
}
