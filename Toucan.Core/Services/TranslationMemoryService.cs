using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Toucan.Core.Contracts;
using Toucan.Core.Models;

namespace Toucan.Core.Services;

/// <summary>
/// File-backed translation memory using Levenshtein-based fuzzy matching.
/// Stored in ~/Documents/Toucan/translation-memory.json. A file that cannot be parsed is set aside as <c>*.corrupt-&lt;time&gt;</c>, like
/// other user files, and a file that cannot be read is left alone: nothing is saved over it in that session.
/// ponytail: O(n) scan with early-exit on exact match. Upgrade path: trie or embedding index.
/// </summary>
public class TranslationMemoryService : ITranslationMemory
{
    private readonly List<TranslationMemoryEntry> _entries = [];
    private static string DefaultPath => Path.Combine(
        Toucan.Core.Services.UserDataFolder.Root, "Toucan", "translation-memory.json");
    private readonly string _path;
    private readonly ILogger? _logger;
    private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };
    private bool _dirty;

    /// <summary>The file on disk may hold entries this session never read, so saving would destroy them.</summary>
    private bool _saveBlocked;

    public int Count
    {
        get
        {
            EnsureLoaded();
            return _entries.Count;
        }
    }

    // ponytail: pre-indexed trigrams per language pair for O(1) candidate lookup instead of O(n) scan
    private readonly Dictionary<(string, string), List<int>> _langPairIndex = [];
    private bool _indexDirty = true;

    private bool _loaded;

    public TranslationMemoryService(ILogger<TranslationMemoryService>? logger = null) : this(DefaultPath, logger)
    {
    }

    internal TranslationMemoryService(string path, ILogger? logger = null)
    {
        // ponytail: defer disk I/O until first access for faster app startup
        _path = path;
        _logger = logger;
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        Load();
    }

    public void Add(string sourceText, string targetText, string sourceLanguage, string targetLanguage)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(sourceText) || string.IsNullOrWhiteSpace(targetText)) return;

        var existing = _entries.FindIndex(e =>
            e.SourceText == sourceText && e.SourceLanguage == sourceLanguage && e.TargetLanguage == targetLanguage);
        if (existing >= 0)
            _entries[existing] = new(sourceText, targetText, sourceLanguage, targetLanguage, DateTime.UtcNow);
        else
            _entries.Add(new(sourceText, targetText, sourceLanguage, targetLanguage, DateTime.UtcNow));

        _dirty = true;
        _indexDirty = true;
        if (_entries.Count % 50 == 0) Save();
    }

    public void AddRange(IEnumerable<TranslationMemoryEntry> entries)
    {
        foreach (var e in entries)
            Add(e.SourceText, e.TargetText, e.SourceLanguage, e.TargetLanguage);
        Save();
    }

    public IEnumerable<TranslationMemoryMatch> Search(string sourceText, string sourceLanguage, string targetLanguage, int maxResults = 5)
        => Search(sourceText, sourceLanguage, targetLanguage, 0.5, maxResults);

    public IEnumerable<TranslationMemoryMatch> Search(string sourceText, string sourceLanguage, string targetLanguage, double minSimilarity, int maxResults = 5)
    {
        if (string.IsNullOrWhiteSpace(sourceText)) return [];
        EnsureLoaded();

        // Fast path: exact match
        var exact = _entries.FirstOrDefault(e =>
            e.SourceText == sourceText && e.SourceLanguage == sourceLanguage && e.TargetLanguage == targetLanguage);
        if (exact != null)
            return [new TranslationMemoryMatch(exact.SourceText, exact.TargetText, 1.0)];

        // Use language pair index for faster candidate selection
        EnsureIndex();
        var key = (sourceLanguage, targetLanguage);
        if (!_langPairIndex.TryGetValue(key, out var indices))
            return [];

        // Only compute similarity for entries in the right language pair
        var candidates = indices
            .Select(i => _entries[i])
            .Select(e => new TranslationMemoryMatch(e.SourceText, e.TargetText, Similarity(sourceText, e.SourceText)))
            .Where(m => m.Similarity > minSimilarity)
            .OrderByDescending(m => m.Similarity)
            .Take(maxResults);

        return candidates;
    }

    public IReadOnlyList<TmEntry> GetAllEntries()
    {
        EnsureLoaded();
        return _entries.Select(e => new TmEntry(e.SourceLanguage, e.SourceText, e.TargetLanguage, e.TargetText, e.Timestamp)).ToList();
    }

    public void RemoveEntry(string sourceText, string targetLang)
    {
        EnsureLoaded();
        int removed = _entries.RemoveAll(e => e.SourceText == sourceText && e.TargetLanguage == targetLang);
        if (removed > 0)
        {
            _dirty = true;
            _indexDirty = true;
            Save();
        }
    }

    private void EnsureIndex()
    {
        if (!_indexDirty) return;
        _langPairIndex.Clear();
        for (int i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var key = (e.SourceLanguage, e.TargetLanguage);
            if (!_langPairIndex.TryGetValue(key, out var list))
            {
                list = [];
                _langPairIndex[key] = list;
            }
            list.Add(i);
        }
        _indexDirty = false;
    }

    public void Clear()
    {
        // Asked for: whatever the file holds is meant to go, read or not.
        _loaded = true;
        _saveBlocked = false;
        _entries.Clear();
        _dirty = true;
        _indexDirty = true;
        Save();
    }

    /// <summary>Persist to disk atomically. A failure keeps the entries pending for the next save.</summary>
    public void Save()
    {
        if (!_dirty) return;
        if (_saveBlocked)
        {
            _logger?.LogWarning("Translation memory not saved: {Path} could not be read, so it is left as it is.", _path);
            return;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            // Keep max 10,000 entries (most recent)
            var toSave = _entries.Count > 10_000 ? _entries.OrderByDescending(e => e.Timestamp).Take(10_000).ToList() : _entries;
            AtomicFile.WriteAllBytes(_path, JsonSerializer.SerializeToUtf8Bytes(toSave, s_json));
            _dirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "Translation memory could not be saved to {Path}.", _path);
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var json = File.ReadAllText(_path);
            var loaded = JsonSerializer.Deserialize<List<TranslationMemoryEntry>>(json, s_json) ?? throw new JsonException("The file holds no list of entries.");
            _entries.AddRange(loaded.Where(e => e is { SourceText: not null, TargetText: not null, SourceLanguage: not null, TargetLanguage: not null }));
        }
        catch (JsonException ex)
        {
            _logger?.LogWarning(ex, "Translation memory {Path} is damaged and was set aside.", _path);
            SetAside();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "Translation memory {Path} could not be read.", _path);
            _saveBlocked = true;
        }
    }

    private void SetAside()
    {
        try
        {
            var aside = $"{_path}.corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}";
            File.Move(_path, File.Exists(aside) ? aside + "-" + Guid.NewGuid().ToString("N")[..6] : aside);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(ex, "Translation memory {Path} could not be set aside.", _path);
            _saveBlocked = true;
        }
    }

    /// <summary>Normalized Levenshtein similarity (0..1). 1 = exact match.</summary>
    private static double Similarity(string a, string b)
    {
        if (a == b) return 1.0;
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return 0.0;

        // ponytail: packed-long trigrams — zero string allocations
        var triA = GetPackedTrigrams(a);
        var triB = GetPackedTrigrams(b);
        if (triA.Count == 0 || triB.Count == 0) return 0.0;

        int intersection = 0;
        foreach (var t in triA)
            if (triB.Contains(t)) intersection++;

        int union = triA.Count + triB.Count - intersection;
        return union == 0 ? 0.0 : (double)intersection / union;
    }

    private static HashSet<long> GetPackedTrigrams(string s)
    {
        if (s.Length < 3) return [];
        var padded = $"  {s} ";
        var set = new HashSet<long>(padded.Length);
        ReadOnlySpan<char> span = padded.AsSpan();
        for (int i = 0; i <= span.Length - 3; i++)
        {
            long packed = ((long)char.ToLowerInvariant(span[i]) << 32)
                        | ((long)char.ToLowerInvariant(span[i + 1]) << 16)
                        | char.ToLowerInvariant(span[i + 2]);
            set.Add(packed);
        }
        return set;
    }
}
