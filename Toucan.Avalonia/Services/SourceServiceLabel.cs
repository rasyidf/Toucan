using Avalonia.Data.Converters;
using Toucan.Avalonia.Locales;
using Toucan.Core.Plugins;
using Toucan.Core.Sources;

namespace Toucan.Avalonia.Services;

/// <summary>A service's name as shown in the app, marked when the connector is a preview.</summary>
public static class SourceServiceLabel
{
    /// <summary>For bindings on a <see cref="RegisteredSourceAdapter"/>.</summary>
    public static readonly IValueConverter Name = new FuncValueConverter<RegisteredSourceAdapter?, string?>(a => a is null ? null : For(a));

    public static string For(RegisteredSourceAdapter adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        var name = adapter.Descriptor.DisplayName;
        return SourcePreview.IsPreview(adapter) ? Loc.T("{0} (preview)").Replace("{0}", name, StringComparison.Ordinal) : name;
    }
}
