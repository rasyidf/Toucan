using Toucan.Core.Models;

namespace Toucan.Core.Services;

/// <summary>
/// Decides which resource file a new key is saved to, per language. A project split into namespace files
/// (<c>en/common.json</c>, <c>id/common.json</c>) keeps a key only in the file its first segments name; when a language
/// lacks that file (two language packs compared side by side rarely hold the same files), the file is planned from the
/// same namespace in another language.
/// </summary>
public static class ResourceRouting
{
    /// <summary>
    /// The namespaces new keys can start with, without the trailing dot, ordered. Empty when the project has a file
    /// without a namespace, where any key fits.
    /// </summary>
    public static IReadOnlyList<string> Namespaces(ProjectSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var documents = settings.ResourceDocuments;
        if (documents.Count == 0 || documents.Any(d => d.Resource.SelectorPrefix.Length == 0)) return [];
        return documents.Select(d => d.Resource.SelectorPrefix.TrimEnd('.')).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>True when <paramref name="key"/> can be saved: a file holds keys without a namespace, or the key starts with a namespace.</summary>
    public static bool CanHold(ProjectSettings settings, string key) =>
        settings.ResourceDocuments.Count == 0 || settings.ResourceDocuments.Any(d => Matches(d.Resource, key));

    /// <summary>
    /// A namespace file can be added for the first segment of <paramref name="key"/>: the project keeps one file per
    /// namespace whose name is the namespace (<c>en/common.json</c>), so <c>newns.hello</c> goes to <c>en/newns.json</c>.
    /// </summary>
    public static bool CanAddNamespace(ProjectSettings settings, string key)
    {
        var dot = key.IndexOf('.', StringComparison.Ordinal);
        return dot > 0 && dot < key.Length - 1 && settings.ResourceDocuments.Count > 0
            && settings.ResourceDocuments.All(d => d.Resource.SelectorPrefix.Length > 0)
            && settings.ResourceDocuments.Any(d => NamespaceTemplate(d.Resource) is not null);
    }

    /// <summary>
    /// The file <paramref name="key"/> is saved to for <paramref name="language"/>: an existing one, or a new descriptor
    /// (<paramref name="created"/> true) planned from the same namespace in another language or, for a new namespace, from
    /// a namespace file of this language. Null when no file fits, or more than one fits equally.
    /// </summary>
    public static ResourceDescriptor? Destination(ProjectSettings settings, string key, string language, out bool created)
    {
        ArgumentNullException.ThrowIfNull(settings);
        created = false;
        var documents = settings.ResourceDocuments.Select(d => d.Resource).ToList();
        string LanguageOf(ResourceDescriptor r) => settings.LanguageAliases?.GetValueOrDefault(r.Language) ?? r.Language;

        // The most specific namespace wins: "common.home." over "common." over a file without one.
        var own = Best(documents.Where(r => LanguageOf(r) == language && Matches(r, key)).ToList(), out var ambiguous);
        if (own is not null || ambiguous) return own;

        var fileLanguage = documents.FirstOrDefault(r => LanguageOf(r) == language)?.Language
            ?? settings.LanguageAliases?.FirstOrDefault(p => p.Value == language).Key ?? language;
        // This language's namespace files: a missing or new namespace file goes beside them.
        var template = documents.Where(r => r.Language == fileLanguage).Select(r => (Resource: r, Folder: NamespaceTemplate(r)))
            .Where(t => t.Folder is not null).OrderBy(t => t.Resource.RelativePath, StringComparer.Ordinal).FirstOrDefault();
        ResourceDescriptor? Planned(ResourceDescriptor origin, string path)
        {
            if (documents.Any(r => SamePath(r.RelativePath, path))) return null;
            return origin with { Id = path, RelativePath = path, Language = fileLanguage, ExtensionData = null };
        }

        // The same namespace exists in other languages only (two language packs rarely hold the same files).
        var siblings = documents.Where(r => LanguageOf(r) != language && Matches(r, key))
            .OrderByDescending(r => r.SelectorPrefix.Length).ThenBy(r => r.RelativePath, StringComparer.Ordinal).ToList();
        foreach (var sibling in siblings)
        {
            var path = template.Resource is not null && NamespaceTemplate(sibling) is not null
                ? template.Folder + System.IO.Path.GetFileName(sibling.RelativePath.Replace('\\', '/'))
                : ForLanguage(sibling, fileLanguage);
            if (path is null) continue;
            var planned = Planned(sibling, path);
            created = planned is not null;
            return planned;
        }

        // A new namespace: a file named after it beside this language's other namespace files.
        if (!CanAddNamespace(settings, key) || template.Resource is null) return null;
        var name = key[..key.IndexOf('.', StringComparison.Ordinal)];
        var newPath = template.Folder + name + System.IO.Path.GetExtension(template.Resource.RelativePath);
        var added = Planned(template.Resource, newPath) is { } resource ? resource with { Package = name, SelectorPrefix = name + "." } : null;
        created = added is not null;
        return added;
    }

    private static bool Matches(ResourceDescriptor resource, string key) =>
        resource.SelectorPrefix.Length == 0 || key.StartsWith(resource.SelectorPrefix, StringComparison.Ordinal) && key.Length > resource.SelectorPrefix.Length;

    private static ResourceDescriptor? Best(List<ResourceDescriptor> candidates, out bool ambiguous)
    {
        ambiguous = false;
        if (candidates.Count == 0) return null;
        var longest = candidates.Max(r => r.SelectorPrefix.Length);
        var best = candidates.Where(r => r.SelectorPrefix.Length == longest).ToList();
        ambiguous = best.Count > 1;
        return ambiguous ? null : best[0];
    }

    /// <summary>
    /// <paramref name="resource"/>'s path for another language: the folder or file named after its language is renamed
    /// (<c>en/common.json</c> → <c>id/common.json</c>, <c>locales/en.json</c> → <c>locales/id.json</c>). Null when the
    /// path does not name the language.
    /// </summary>
    internal static string? ForLanguage(ResourceDescriptor resource, string language)
    {
        var segments = resource.RelativePath.Replace('\\', '/').Split('/');
        var last = segments.Length - 1;
        var extension = System.IO.Path.GetExtension(segments[last]);
        // The deepest segment naming the language: "projA/en/common.json" renames "en", not a folder above it.
        for (var i = last; i >= 0; i--)
        {
            var name = i == last ? System.IO.Path.GetFileNameWithoutExtension(segments[i]) : segments[i];
            if (string.Equals(name, resource.Language, StringComparison.OrdinalIgnoreCase))
            {
                segments[i] = i == last ? language + extension : language;
                return string.Join('/', segments);
            }
            // A namespace and language in the file name: "common.en.json", "common-en.json", "common_en.json".
            if (i == last && name.Length > resource.Language.Length + 1 && name.EndsWith(resource.Language, StringComparison.OrdinalIgnoreCase)
                && name[^(resource.Language.Length + 1)] is '.' or '-' or '_')
            {
                segments[i] = name[..^resource.Language.Length] + language + extension;
                return string.Join('/', segments);
            }
        }
        return null;
    }

    /// <summary>The folder (with trailing slash) of a namespace file named after its namespace, or null for any other file.</summary>
    private static string? NamespaceTemplate(ResourceDescriptor resource)
    {
        var path = resource.RelativePath.Replace('\\', '/');
        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        if (resource.SelectorPrefix != stem + ".") return null;
        var slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..(slash + 1)];
    }

    /// <summary>Two relative paths name the same file (case-insensitively except on Linux).</summary>
    internal static bool SamePath(string a, string b) =>
        string.Equals(a.Replace('\\', '/'), b.Replace('\\', '/'), OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
