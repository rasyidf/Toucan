using Toucan.Avalonia.Views.Dev;
using Toucan.Core.Options;

namespace Toucan.Avalonia.Services;

/// <summary>Opens developer windows. One component gallery at a time: asking again brings the open one to the front.</summary>
public static class DeveloperTools
{
    private static ComponentGalleryWindow? s_gallery;

    /// <summary>Shows the component gallery. Closing it restores the theme and the color scheme in <paramref name="options"/>.</summary>
    public static ComponentGalleryWindow ShowGallery(AppOptions? options)
    {
        if (s_gallery is { } open)
        {
            open.Activate();
            return open;
        }
        var window = new ComponentGalleryWindow(options is null ? null : () => ColorSchemeService.Apply(options));
        window.Closed += (_, _) => s_gallery = null;
        s_gallery = window;
        window.Show();
        return window;
    }
}
