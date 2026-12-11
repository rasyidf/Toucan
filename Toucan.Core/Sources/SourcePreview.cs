using Toucan.Core.Plugins;

namespace Toucan.Core.Sources;

/// <summary>
/// Connectors that ship as a preview. Display only: this is kept on the host so a 1.x plugin manifest and adapter descriptor stay as
/// frozen, and a service's <c>DisplayName</c>, which also names folders and project labels, stays as it is.
/// </summary>
public static class SourcePreview
{
    private static readonly HashSet<string> s_plugins = new(StringComparer.Ordinal) { "crowdin.connector" };

    public static bool IsPreview(RegisteredSourceAdapter adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        return s_plugins.Contains(adapter.PluginId);
    }
}
