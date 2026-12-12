using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Models;
using Toucan.Core.Services.SaveStrategies;

namespace Toucan.Core.Services.LoadStrategies;

public partial class JsonLoadStrategy(IFileService fileService, ILogger<JsonLoadStrategy> logger) : ILoadStrategy, IResourceLoadStrategy, IResourceDiscoveryStrategy
{
    public string FormatId => FormatIds.Json;

    private static readonly HashSet<string> s_excludedFiles = new(StringComparer.OrdinalIgnoreCase)
        { "toucan.tproj", "package.json", "package-lock.json", "tsconfig.json", "global.json", "appsettings.json" };

    public IEnumerable<TranslationItem> Load(string folder)
    {
        if (string.IsNullOrEmpty(folder)) return [];

        var files = FileEnumerator.EnumerateFiles(
            folder,
            "*.json",
            EnumerateOptions.SkipNestedLocaleDirs | EnumerateOptions.SkipToucanSidecars,
            s_excludedFiles);

        var items = new List<TranslationItem>();

        foreach (var (filePath, lang, prefix) in Classify(folder, files))
        {
            var filename = Path.GetFileName(filePath);
            if (string.IsNullOrEmpty(lang)) continue; // Skip files where language can't be determined
            var folderOfFile = Path.GetDirectoryName(filePath) ?? folder;
            var content = fileService.ReadText(folderOfFile, filename);

            if (string.IsNullOrWhiteSpace(content)) continue;

            var resource = Describe(folder, filePath, lang, prefix);
            var parsed = ResourceJsonCodec.Read(content, resource).Entries.ToList();
            foreach (var item in parsed) (item.FormatData ??= new())["json.file"] = resource.RelativePath;

            items.AddRange(parsed);

            if (items.Count == 0)
                items.Add(new TranslationItem { Language = lang });
        }

        return items;
    }

    public IEnumerable<ResourceDescriptor> DiscoverResources(string projectRoot)
    {
        var files = FileEnumerator.EnumerateFiles(projectRoot, "*.json", EnumerateOptions.SkipNestedLocaleDirs | EnumerateOptions.SkipToucanSidecars, s_excludedFiles);
        foreach (var (file, language, prefix) in Classify(projectRoot, files))
            if (!string.IsNullOrEmpty(language)) yield return Describe(projectRoot, file, language, prefix);
    }

    private static ResourceDescriptor Describe(string root, string file, string language, string prefix) => new()
    {
        Id = Path.GetRelativePath(root, file).Replace('\\', '/'),
        RelativePath = Path.GetRelativePath(root, file).Replace('\\', '/'),
        Language = language,
        FormatId = FormatIds.Json,
        Package = string.IsNullOrEmpty(prefix) ? "main" : prefix,
        SelectorPrefix = string.IsNullOrEmpty(prefix) ? "" : prefix + "."
    };

    public ResourceReadResult ReadResource(ResourceReadRequest request)
    {
        if (logger.IsEnabled(LogLevel.Debug)) logger.LogDebug("Reading explicit JSON resource {Resource}", request.Resource.RelativePath);
        request.CancellationToken.ThrowIfCancellationRequested();
        var file = ResourceFilePath.Resolve(request.ProjectRoot, request.Resource.RelativePath);
        var options = ResourceOptions.Resolve(request.Resource.Options, request.ProjectOptions, null, new ResourceOptions { InputEncoding = "UTF-8" });
        var content = ResourceText.Read(request, out var encoding);
        FormatJsTarget.Validate(content, request.Resource);
        var loaded = ResourceJsonCodec.Read(content, request.Resource, request.ProjectOptions, request.CancellationToken);
        loaded.Document!.DetectedOptions = JsonSaveStrategy.Detect(content, encoding, request.Resource);
        return loaded;
    }

    /// <summary>
    /// The language and key prefix of every file. The language is the first folder named after one (or the folder after
    /// <c>locales</c>), else the file name: <c>en.json</c>, or a namespace and language joined by <c>.</c>, <c>-</c> or
    /// <c>_</c> (<c>common.en.json</c>, <c>common-en.json</c>). Folders and file names after the language name the
    /// namespace (<c>en/common.json</c>). Folders before it (<c>i18n/</c>, <c>v1/</c>, <c>common/</c> in
    /// <c>common/en.json</c>) are left out of the key, unless two files would otherwise hold the same keys in one language
    /// and differ only in the folder just above the language (<c>common/en.json</c> and <c>auth/en.json</c>,
    /// <c>v1/en/…</c> and <c>v2/en/…</c>); then that folder starts every file's prefix. Files that differ higher up
    /// (<c>app-one/locales/en.json</c>, <c>app-two/locales/en.json</c>) are separate projects and are left to clash.
    /// </summary>
    internal static IReadOnlyList<(string File, string Language, string Prefix)> Classify(string rootFolder, IEnumerable<string> files)
    {
        var parsed = files.Select(file => (File: file, Parts: Parse(rootFolder, file))).ToList();
        var clashes = parsed.GroupBy(p => (p.Parts.Language, p.Parts.Prefix))
            .Select(g => g.Select(p => p.Parts.Leading).DistinctBy(l => string.Join('/', l), StringComparer.Ordinal).ToList())
            .Where(l => l.Count > 1).ToList();
        var needed = clashes.Count > 0 && clashes.All(leading => leading.All(l => l.Length > 0)
            && leading.Select(l => string.Join('/', l[..^1])).Distinct(StringComparer.Ordinal).Count() == 1);
        return parsed.Select(p => (p.File, p.Parts.Language,
            needed && p.Parts.Leading.Length > 0 ? string.Join('.', new[] { p.Parts.Leading[^1], p.Parts.Prefix }.Where(s => s.Length > 0)) : p.Parts.Prefix)).ToList();
    }

    private static (string Language, string Prefix, string[] Leading) Parse(string rootFolder, string filePath)
    {
        var relative = Path.GetRelativePath(rootFolder, filePath);
        var segments = relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        var stem = Path.GetFileNameWithoutExtension(segments[^1]);
        var folders = segments[..^1];

        var localesIdx = Array.FindIndex(folders, s => s.Equals("locales", StringComparison.OrdinalIgnoreCase));
        var languageIdx = localesIdx >= 0 && localesIdx < folders.Length - 1 ? localesIdx + 1 : Array.FindIndex(folders, IsLanguageCandidate);
        if (languageIdx >= 0)
        {
            var after = folders[(languageIdx + 1)..].Append(stem);
            return (folders[languageIdx], string.Join('.', after), folders[..languageIdx]);
        }

        // The file name holds the language: "en", or a namespace and a language ("common.en", "common-en", "common_en").
        var leading = folders;
        if (IsLanguageCandidate(stem)) return (stem, string.Empty, leading);
        for (var i = 1; i < stem.Length - 1; i++)
            if (stem[i] is '.' or '-' or '_' && IsLanguageCandidate(stem[(i + 1)..]))
                return (stem[(i + 1)..], stem[..i], leading);
        // Nothing names a language: the file name is taken as one, as before.
        return (stem, string.Empty, leading);
    }

    private static bool IsLanguageCandidate(string segment) =>
        !string.IsNullOrWhiteSpace(segment) && LanguagePattern().IsMatch(segment);

    [GeneratedRegex(@"^[a-z]{2}(-[A-Za-z0-9]+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex LanguagePattern();
}
