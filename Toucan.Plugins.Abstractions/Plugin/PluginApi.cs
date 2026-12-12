namespace Toucan.Plugins;

/// <summary>Versioning for the plugin contract.</summary>
public static class PluginApi
{
    /// <summary>
    /// Version of the plugin API this build of Toucan implements. A plugin loads when its manifest <c>apiVersion</c>
    /// has the same major version and a minor version no newer than this one. Toucan 1.0 starts at 1.0; the 0.23 to 0.26
    /// previews numbered the same API 1.1 to 1.3 (see <see cref="IsPreviewNumbering"/>).
    /// </summary>
    public static readonly Version Current = new(1, 0);

    /// <summary>
    /// True for the 1.1 to 1.3 that Toucan 0.23 to 0.26 used while the API was designed, as long as this host implements
    /// an older minor. Such a plugin is refused with a request to rebuild against 1.0, not just "newer than this Toucan".
    /// </summary>
    public static bool IsPreviewNumbering(Version pluginApiVersion)
    {
        ArgumentNullException.ThrowIfNull(pluginApiVersion);
        return pluginApiVersion.Major == 1 && pluginApiVersion.Minor is >= 1 and <= 3 && pluginApiVersion.Minor > Current.Minor;
    }

    public static bool IsCompatible(Version pluginApiVersion)
    {
        ArgumentNullException.ThrowIfNull(pluginApiVersion);
        return pluginApiVersion.Major == Current.Major && pluginApiVersion.Minor <= Current.Minor;
    }
}
