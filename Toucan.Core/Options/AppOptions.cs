using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Toucan.Core.Options;

/// <summary>
/// Global application preferences. Stored in ~/Documents/Toucan/settings.json.
/// NOT project-specific — project settings live in toucan.project.
/// </summary>
public class AppOptions
{
    // --- UI preferences ---
    public string DefaultLanguage { get; set; } = "en-US";
    public string Theme { get; set; } = "System";
    public string BackdropType { get; set; } = "Mica";
    /// <summary>Color palette: "Toucan", "One" or "Solarized". <see cref="Theme"/> picks its light or dark variant.</summary>
    public string Palette { get; set; } = "Toucan";
    /// <summary>Name of the selected color scheme preset, or "Custom" when <see cref="AccentColor"/> matches no preset.</summary>
    public string ColorScheme { get; set; } = "Toucan";
    /// <summary>Accent color as #RRGGBB; null uses the preset's own accent.</summary>
    public string? AccentColor { get; set; }
    /// <summary>User edits to individual theme colors, keyed "Dark:CardBackgroundBrush" for the Toucan palette and "Solarized:Dark:CardBackgroundBrush" for others, values #RRGGBB.</summary>
    public Dictionary<string, string> SchemeColors { get; set; } = [];
    /// <summary>"Stable" or "Preview": which GitHub releases "Check for updates" considers.</summary>
    public string UpdateChannel { get; set; } = "Stable";
    /// <summary>
    /// True once the user picked a channel in Settings. Until then a pre-release (1.0.0-rc.2) checks the Preview channel,
    /// so release-candidate testers hear about the next candidate (APP-07); settings saved before this field read as false.
    /// </summary>
    public bool UpdateChannelChosen { get; set; }
    /// <summary>Look for a newer release when Toucan starts (at most daily) and notify the user.</summary>
    public bool CheckForUpdatesOnStartup { get; set; } = true;
    public bool AutoInstallUpdates { get; set; }
    public DateTime? LastUpdateCheckUtc { get; set; }
    public string AppLanguage { get; set; } = "en-US";
    public double FontSize { get; set; } = 13;
    public int PageSize { get; set; } = 15;
    public int MaxItems { get; set; } = 5000;
    public int TruncateResultsOver { get; set; } = 5000;
    public int LoadingDepth { get; set; } = 1;

    // --- Machine Translation (AI settings are in ai.json, see AiSettings) ---
    public string Formality { get; set; } = "Default";
    public string Context { get; set; } = string.Empty;
    public string LastProvider { get; set; } = "Google";

    // --- Copy Templates (1-5 dynamic list) ---
    public List<string> CopyTemplates { get; set; } = ["%1", "{ this.props.t('%1') }", "{ t('%1') }"];

    /// <summary>User-assigned keyboard shortcuts by command ID (<c>Mod+Shift+K</c>); an empty value unbinds the command.</summary>
    public Dictionary<string, string> CustomShortcuts { get; set; } = [];

    // --- Editor behavior ---
    /// <summary>Desktop editor layout: Cards, Rows, or Focused.</summary>
    public string EditorLayout { get; set; } = "Cards";
    public bool PlainTextKeys { get; set; }
    /// <summary>Show an inline warning on a target value when it is missing a {{ }} placeholder its source has.</summary>
    public bool ShowPlaceholderWarnings { get; set; } = true;
    public List<string> FilterHistory { get; set; } = [];
    /// <summary>Lists developer commands, such as the component gallery, in the command palette.</summary>
    public bool DeveloperTools { get; set; }
    /// <summary>Write Debug entries to the log file too, for diagnosing a problem. TOUCAN_LOG_LEVEL overrides it.</summary>
    public bool DetailedLogging { get; set; }
    /// <summary>The most disk the log folder uses, in megabytes; past it the oldest log files are deleted.</summary>
    public int LogFolderLimitMegabytes { get; set; } = Toucan.Core.Logging.RollingFileSink.DefaultTotalMegabytes;
    public List<string> SuggestedLanguages { get; set; } = ["en-US", "id-ID", "zh-CN", "fr-FR", "es-ES"];

    // --- Translation Memory ---
    public double TmSimilarityThreshold { get; set; } = 0.7;
    public bool TmGlobalScope { get; set; } = true;
    public bool TmAutoSuggest { get; set; } = true;
    public int TmMaxSuggestions { get; set; } = 5;

    // --- Recent projects ---
    public int RecentProjectsLimit { get; set; } = 10;
    public bool ClearRecentKeepsPinned { get; set; } = true;
    /// <summary>Use the language of the most recently opened project instead of <see cref="DefaultLanguage"/>.</summary>
    public bool DetectLanguageFromRecent { get; set; }

    // --- Default project languages ---
    public List<string> DefaultProjectLanguages { get; set; } = ["en-US"];
    // --- Onboarding ---
    /// <summary>The onboarding version the user has completed; 0 means first run. Onboarding asks whether to use AI.</summary>
    public int OnboardingVersion { get; set; }
    public bool WorkflowGuideDismissed { get; set; }

    /// <summary>True once the user has dismissed the tips on the Start screen (opening folders, the editing workflow).</summary>
    public bool StartTipsDismissed { get; set; }

    /// <summary>True once the user has seen (or dismissed) the one-time feature tour.</summary>
    public bool FeatureTourSeen { get; set; }

    // --- Last session state ---
    public string? LastProjectPath { get; set; }
    public bool OpenLastProjectOnStartup { get; set; } = true;

    private static readonly string s_path = Path.Combine(
        Toucan.Core.Services.UserDataFolder.Root, "Toucan");

    private static readonly JsonSerializerOptions s_options = new() { WriteIndented = true };

    /// <summary>Settings this build does not know (added by a newer Toucan), written back unchanged.</summary>
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownSettings { get; set; }

    public static AppOptions LoadFromDisk()
    {
        var file = Path.Combine(s_path, "settings.json");
        if (!File.Exists(file)) return new AppOptions();

        try
        {
            var options = JsonSerializer.Deserialize<AppOptions>(File.ReadAllText(file), s_options) ?? new AppOptions();
            if (options.PageSize <= 0) options.PageSize = 100;
            if (options.MaxItems <= 0) options.MaxItems = 100;
            if (options.TruncateResultsOver <= 0) options.TruncateResultsOver = 2000;
            if (options.LoadingDepth <= 0) options.LoadingDepth = 1;
            if (options.RecentProjectsLimit <= 0) options.RecentProjectsLimit = 10;
            return options;
        }
        catch (JsonException ex)
        {
            // Unreadable: set it aside so the defaults saved next do not replace it without a trace.
            Toucan.Core.Services.CorruptFile.SetAside(file, "Settings", "could not be read; Toucan started with the default settings", ex);
            return new AppOptions();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toucan.Core.Logging.Fallbacks.Shared.Record("Settings", $"settings.json could not be read, so Toucan uses the default settings this time: {ex.Message}", error: ex);
            return new AppOptions();
        }
    }

    public void ToDisk()
    {
        Directory.CreateDirectory(s_path);
        Toucan.Core.Services.AtomicFile.WriteAllText(Path.Combine(s_path, "settings.json"), JsonSerializer.Serialize(this, s_options));
    }
}
