using System.Text.RegularExpressions;
using Toucan.Core.Contracts.Services;
using Toucan.Core.Models;
using Toucan.Extensions;

namespace Toucan.Core.Services.SaveStrategies;

public partial class JsonSaveStrategy(IFileService fileService) : ISaveStrategy, IResourceSaveStrategy, IResourceOptionsProvider, IResourceDialectProvider
{
    public IReadOnlyList<ResourceDialectChoice> Dialects => [new(null, "Generic JSON"), new("formatjs-target", "FormatJS target")];
    public IReadOnlySet<string> SupportedOptions(ResourceDescriptor resource) => resource.Dialect == "formatjs-target" ? ResourceOptionFields.With("Indent") : ResourceOptionFields.With("Layout", "Delimiter", "Arrays", "Indent", "UnicodeEscapes");

    /// <summary>Generic JSON detects its Unicode escapes so Preserve can keep them; FormatJS targets keep the Always default.</summary>
    internal static ResourceOptions Detect(string content, string? encoding, ResourceDescriptor resource) =>
        ResourceText.Detect(content, encoding) with
        {
            UnicodeEscapes = resource.Dialect == "formatjs-target" ? null : ResourceText.DetectJsonEscapes(content),
            Layout = ResourceJsonCodec.DetectLayout(content),
        };

    public string FormatId => FormatIds.Json;

    public FormatSupport Support { get; } = new(
        FormatEditing.Full,
        "Any JSON object; nested objects and arrays",
        ["Nested keys", "arrays", "multiline text", "escapes", "numbers and booleans left unedited", "placeholders", "typed exact-resource paths and null/empty document nodes", "selected indentation, ordering and Unicode escape policy"],
        ["Comments (JSON has none)", "Folder-only APIs do not retain opaque document state"]);
    public string DisplayName => "JSON (flat)";
    public IReadOnlyList<string> FileExtensions => [".json"];
    public string DefaultFilePath(string language) => $"{language}.json";

    public void Save(string path, SaveContext context)
    {
        if (context?.LanguageDictionary == null) return;
        if (context.Documents.Count > 0)
        {
            var entries = context.LanguageDictionary.Values.SelectMany(i => i).ToList();
            foreach (var document in context.Documents)
                WriteResource(new ResourceWriteRequest(path, document, entries.Where(i => i.Identity?.ResourceId == document.Resource.Id).ToList(),
                    ResourceOptions.Resolve(context.ResourceOptions, new ResourceOptions { SaveEmptyTranslations = context.SaveEmptyTranslations }, null, null)));
            return;
        }
        foreach (var (language, list) in context.LanguageDictionary)
        {
            foreach (var group in list.GroupBy(i => i.FormatData?.GetValueOrDefault("json.file") ?? language + ".json"))
            {
                if (group.All(i => i.Identity is not null))
                {
                    var resource = new ResourceDocumentState
                    {
                        Resource = new ResourceDescriptor
                        { Id = group.First().Identity!.ResourceId, RelativePath = group.Key, Language = language, FormatId = FormatId }
                    };
                    WriteResource(new ResourceWriteRequest(path, resource, group.ForSave(context).ToList()));
                    continue;
                }
                var root = new Dictionary<string, object>();
                // ponytail: sort by namespace so JSON keys are stable across saves (reduces VCS noise)
                foreach (var item in group.ForSave(context).OrderBy(i => i.Namespace, StringComparer.Ordinal))
                {
                    var key = item.FormatData?.ContainsKey("json.file") == true
                        ? item.Namespace : item.Namespace;
                    if (context.JsonLayout == "flat") root[key] = TypedValue(item);
                    else SetNestedValue(root, key, TypedValue(item));
                }
                var target = Path.GetFullPath(Path.Combine(path, group.Key));
                if (!target.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("JSON output must stay inside the project.");
                fileService.Save(Path.GetDirectoryName(target)!, Path.GetFileName(target), root);
            }
        }
    }

    public ResourceWriteResult WriteResource(ResourceWriteRequest request)
    {
        request.CancellationToken.ThrowIfCancellationRequested();
        if (request.Entries.Any(i => i.Identity is { } identity && identity.ResourceId != request.Document.Resource.Id))
            return new ResourceWriteResult([new ResourceDiagnostic("resource.foreign-entry", "An entry belongs to a different resource.",
                ResourceDiagnosticSeverity.Error, request.Document.Resource.RelativePath)]);
        var file = ResourceFilePath.Resolve(request.ProjectRoot, request.Document.Resource.RelativePath);
        var content = ResourceJsonCodec.Write(request.Document, request.Entries, request.ProjectOptions);
        FormatJsTarget.Validate(content, request.Document.Resource);
        request.CancellationToken.ThrowIfCancellationRequested();
        var layout = request.Document.DetectedOptions.Layout;
        ResourceText.Write(request, content);
        // Writing detects the text options again; the key layout is the file's, or what it had when it was still empty.
        request.Document.DetectedOptions = request.Document.DetectedOptions with { Layout = ResourceJsonCodec.DetectLayout(content) ?? layout };
        if (request.Document.Resource.Dialect != "formatjs-target")
            request.Document.DetectedOptions = request.Document.DetectedOptions with { UnicodeEscapes = ResourceText.DetectJsonEscapes(content) };
        ResourceJsonCodec.AcceptWrite(request.Document, request.Entries, content);
        return new ResourceWriteResult([]);
    }

    /// <summary>An untouched number or boolean goes back as JSON of the same type; an edited one becomes a string.</summary>
    private static object TypedValue(TranslationItem item)
    {
        var value = item.Value ?? string.Empty;
        if (item.FormatData?.GetValueOrDefault(NestedJsonParser.JsonScalarKey) is { } raw)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(raw);
                if (doc.RootElement.ToString() == value) return doc.RootElement.Clone();
            }
            catch (System.Text.Json.JsonException) { }
        }
        return value;
    }

    // ponytail: parses dot-separated keys with [N] array indices into nested dicts/lists.
    // Ceiling: O(n*d) where n=items, d=depth; fine for i18n files.
    private static void SetNestedValue(Dictionary<string, object> root, string ns, object value)
    {
        var segments = ParseSegments(ns);
        object current = root;

        for (int i = 0; i < segments.Count - 1; i++)
        {
            var seg = segments[i];
            var next = segments[i + 1];
            object child = next.Index.HasValue ? (object)new List<object>() : new Dictionary<string, object>();

            if (current is Dictionary<string, object> dict)
            {
                if (!dict.TryGetValue(seg.Key, out var existing))
                    dict[seg.Key] = child;
                else
                    child = existing;

                if (seg.Index.HasValue)
                {
                    var list = EnsureList(dict, seg.Key);
                    child = EnsureListIndex(list, seg.Index.Value, next.Index.HasValue ? (object)new List<object>() : new Dictionary<string, object>());
                    current = child;
                    continue;
                }
                current = dict[seg.Key];
            }
            else if (current is List<object> list)
            {
                if (seg.Index.HasValue)
                {
                    current = EnsureListIndex(list, seg.Index.Value, next.Index.HasValue ? (object)new List<object>() : new Dictionary<string, object>());
                }
            }
        }

        // Set the final value
        var last = segments[^1];
        if (current is Dictionary<string, object> parentDict)
        {
            if (last.Index.HasValue)
            {
                var list = EnsureList(parentDict, last.Key);
                EnsureListIndex(list, last.Index.Value, value, overwrite: true);
            }
            else
            {
                parentDict[last.Key] = value;
            }
        }
        else if (current is List<object> parentList && last.Index.HasValue)
        {
            EnsureListIndex(parentList, last.Index.Value, value, overwrite: true);
        }
    }

    private static List<object> EnsureList(Dictionary<string, object> dict, string key)
    {
        if (dict.TryGetValue(key, out var val) && val is List<object> existing)
            return existing;
        var list = new List<object>();
        dict[key] = list;
        return list;
    }

    private static object EnsureListIndex(List<object> list, int index, object defaultValue, bool overwrite = false)
    {
        while (list.Count <= index) list.Add(null!);
        if (overwrite || list[index] == null)
            list[index] = defaultValue;
        return list[index];
    }

    private static readonly Regex ArrayPattern = new(@"\[(\d+)\]", RegexOptions.Compiled);

    private record struct Segment(string Key, int? Index);

    private static List<Segment> ParseSegments(string ns)
    {
        var result = new List<Segment>();
        var parts = ns.Split('.');
        foreach (var part in parts)
        {
            var match = ArrayPattern.Match(part);
            if (match.Success)
            {
                var key = part[..match.Index];
                if (!string.IsNullOrEmpty(key))
                    result.Add(new Segment(key, null));
                result.Add(new Segment(key, int.Parse(match.Groups[1].Value)));
            }
            else
            {
                result.Add(new Segment(part, null));
            }
        }
        return result;
    }

    public Task SaveAsync(string path, SaveContext context) => Task.Run(() => Save(path, context));
}
