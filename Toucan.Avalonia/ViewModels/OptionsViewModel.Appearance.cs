using System.Collections.ObjectModel;
using System.Reflection;
using Avalonia.Media;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toucan.Avalonia.Services;

namespace Toucan.Avalonia.ViewModels;

/// <summary>Color scheme editor (Appearance page) and update check (About page).</summary>
public partial class OptionsViewModel
{
    public static IReadOnlyList<string> SchemeNames => ColorSchemeService.SchemeNames;
    public static IReadOnlyList<ColorSchemePreset> SchemePresets => ColorSchemeService.Presets;
    public static IReadOnlyList<string> PaletteOptions { get; } = [.. ColorSchemeService.Palettes.Select(p => p.Name)];
    public static IReadOnlyList<string> VariantOptions { get; } = ["Light", "Dark"];
    public static IReadOnlyList<string> UpdateChannelOptions { get; } = ["Stable", "Preview"];
    /// <summary>The channel shown when settings were loaded; a different one on save means the user chose it.</summary>
    private string _loadedUpdateChannel = "Stable";

    /// <summary>The color palette; the theme setting picks its light or dark variant.</summary>
    [ObservableProperty] private string palette = ColorSchemeService.DefaultPalette;
    [ObservableProperty] private string colorScheme = "Toucan";
    [ObservableProperty] private string accentHex = ColorSchemeService.Presets[0].Accent;
    [ObservableProperty] private string editingVariant = "Light";
    [ObservableProperty] private IBrush accentBrush = Brush.Parse(ColorSchemeService.Presets[0].Accent);
    [ObservableProperty] private bool accentInvalid;

    /// <summary>Colors of the variant being edited (<see cref="EditingVariant"/>).</summary>
    public ObservableCollection<SchemeColorItem> SchemeColorItems { get; } = [];

    /// <summary><see cref="ColorSchemeService.OverrideKey"/> → "#RRGGBB" for every color that differs from its palette's default.</summary>
    private Dictionary<string, string> _schemeOverrides = [];
    private bool _schemeLoading;

    /// <summary>Scheme as saved on disk; what Cancel puts back after a live preview.</summary>
    private (string Palette, string Scheme, string? Accent, Dictionary<string, string> Colors) _savedScheme;

    private void LoadSchemeFromOptions()
    {
        _schemeLoading = true;
        var opts = AppOptions;
        _schemeOverrides = new Dictionary<string, string>(opts.SchemeColors ?? [], StringComparer.OrdinalIgnoreCase);
        Palette = ColorSchemeService.PaletteNamed(opts.Palette).Name;
        var preset = ColorSchemeService.PresetNamed(opts.ColorScheme);
        ColorScheme = preset?.Name ?? (string.IsNullOrEmpty(opts.AccentColor) ? ColorSchemeService.Presets[0].Name : ColorSchemeService.Custom);
        AccentHex = ColorSchemeService.TryParseColor(opts.AccentColor, out var accent) ? ColorSchemeService.Hex(accent) : (preset ?? ColorSchemeService.Presets[0]).Accent;
        EditingVariant = global::Avalonia.Threading.Dispatcher.UIThread.CheckAccess() && global::Avalonia.Application.Current?.ActualThemeVariant == ThemeVariant.Dark ? "Dark" : "Light";
        var firstLoad = _savedScheme.Colors is null;
        if (firstLoad) _savedScheme = (Palette, opts.ColorScheme, opts.AccentColor, new Dictionary<string, string>(_schemeOverrides));
        _schemeLoading = false;
        RebuildSchemeItems();
        if (!firstLoad) PreviewScheme(); // "Reset all settings" shows the defaults live; Cancel still restores the saved scheme
        // Show the channel checks really use: Preview for a release candidate whose user never chose one (APP-07).
        var channel = UpdateService.EffectiveChannel(opts, UpdateService.CurrentVersion);
        UpdateChannel = UpdateChannelOptions.Contains(channel) ? channel : "Stable";
        _loadedUpdateChannel = UpdateChannel;
        CheckForUpdatesOnStartup = opts.CheckForUpdatesOnStartup;
        AutoInstallUpdates = opts.AutoInstallUpdates;
        if (UpdateInstaller.Ready) UpdateStatus = Locales.Loc.T("Update ready. Quit Toucan to install.");
    }

    private void SaveSchemeToOptions()
    {
        AppOptions.Palette = Palette;
        AppOptions.ColorScheme = ColorScheme;
        AppOptions.AccentColor = AccentHex;
        AppOptions.SchemeColors = new Dictionary<string, string>(_schemeOverrides);
        // Changing the channel here is the user's choice from then on; saving other settings is not.
        if (!string.Equals(UpdateChannel, _loadedUpdateChannel, StringComparison.Ordinal)) AppOptions.UpdateChannelChosen = true;
        if (AppOptions.UpdateChannelChosen) AppOptions.UpdateChannel = UpdateChannel;
        _loadedUpdateChannel = UpdateChannel;
        AppOptions.CheckForUpdatesOnStartup = CheckForUpdatesOnStartup;
        AppOptions.AutoInstallUpdates = AutoInstallUpdates;
        _savedScheme = (AppOptions.Palette, AppOptions.ColorScheme, AppOptions.AccentColor, new Dictionary<string, string>(_schemeOverrides));
    }

    /// <summary>Puts the saved scheme back; called when the dialog closes without saving.</summary>
    public void RevertSchemePreview() => ColorSchemeService.Apply(_savedScheme.Palette, _savedScheme.Scheme, _savedScheme.Accent, _savedScheme.Colors);

    private void PreviewScheme()
    {
        if (_schemeLoading) return;
        ColorSchemeService.Apply(Palette, ColorScheme, AccentHex, _schemeOverrides);
    }

    partial void OnPaletteChanged(string value)
    {
        if (_schemeLoading) return;
        RebuildSchemeItems();
        // A palette brings its own accent, as picking a preset does; the user can pick another one afterwards.
        if (ColorSchemeService.PresetNamed(value) is { } accent && ColorScheme != accent.Name) ColorScheme = accent.Name; // previews
        else PreviewScheme();
    }

    partial void OnColorSchemeChanged(string value)
    {
        if (_schemeLoading) return;
        if (ColorSchemeService.PresetNamed(value) is { } preset && !string.Equals(AccentHex, preset.Accent, StringComparison.OrdinalIgnoreCase))
        {
            _schemeLoading = true;
            AccentHex = preset.Accent;
            _schemeLoading = false;
            UpdateAccentBrush();
        }
        PreviewScheme();
    }

    partial void OnAccentHexChanged(string value)
    {
        if (_schemeLoading) return;
        AccentInvalid = !ColorSchemeService.TryParseColor(value, out _);
        if (AccentInvalid) return;
        UpdateAccentBrush();
        // Typing a color that is not a preset makes the scheme "Custom".
        var match = ColorSchemeService.Presets.FirstOrDefault(p => string.Equals(p.Accent, value.Trim(), StringComparison.OrdinalIgnoreCase));
        _schemeLoading = true;
        ColorScheme = match?.Name ?? ColorSchemeService.Custom;
        _schemeLoading = false;
        PreviewScheme();
    }

    private void UpdateAccentBrush()
    {
        if (ColorSchemeService.TryParseColor(AccentHex, out var c)) AccentBrush = new SolidColorBrush(c);
    }

    partial void OnEditingVariantChanged(string value) { if (!_schemeLoading) RebuildSchemeItems(); }

    private ThemeVariant Variant => EditingVariant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;

    private void RebuildSchemeItems()
    {
        SchemeColorItems.Clear();
        foreach (var token in ColorSchemeService.Tokens)
        {
            var key = ColorSchemeService.OverrideKey(Palette, Variant, token.Key);
            var item = new SchemeColorItem(token.Label, ColorSchemeService.Hex(ColorSchemeService.DefaultColor(Palette, Variant, token.Key)), OnSchemeColorEdited, key);
            item.Load(_schemeOverrides.TryGetValue(key, out var hex) ? hex : null);
            SchemeColorItems.Add(item);
        }
    }

    private void OnSchemeColorEdited(SchemeColorItem item)
    {
        if (item.IsOverridden && item.IsValid) _schemeOverrides[item.StorageKey] = ColorSchemeService.TryParseColor(item.Hex, out var c) ? ColorSchemeService.Hex(c) : item.Hex;
        else if (!item.IsOverridden) _schemeOverrides.Remove(item.StorageKey);
        PreviewScheme();
    }

    [RelayCommand]
    private void SelectPreset(string? name) { if (!string.IsNullOrEmpty(name)) ColorScheme = name; }

    [RelayCommand]
    private void ResetSchemeColors()
    {
        foreach (var token in ColorSchemeService.Tokens) _schemeOverrides.Remove(ColorSchemeService.OverrideKey(Palette, Variant, token.Key));
        RebuildSchemeItems();
        PreviewScheme();
    }

    [RelayCommand]
    private void ResetColorScheme()
    {
        _schemeOverrides.Clear();
        _schemeLoading = true;
        Palette = ColorSchemeService.DefaultPalette;
        _schemeLoading = false;
        ColorScheme = ColorSchemeService.Presets[0].Name;
        RebuildSchemeItems();
        PreviewScheme();
    }

    // ----- Updates -----

    private readonly UpdateInstaller? _installer = UpdateInstaller.Detect();
    private string? _updateVersion;

    partial void OnUpdateChannelChanged(string value)
    {
        HasUpdate = false;
        UpdateStatus = string.Empty;
    }

    public bool UpdateReady => UpdateInstaller.Ready;
    internal bool RestartRequested { get; private set; }

    [RelayCommand]
    private void RestartAndInstall()
    {
        if (!UpdateReady) return;
        RestartRequested = true;
        Save();
    }

    public bool CanInstallUpdates => _installer is not null;
    [ObservableProperty] private bool autoInstallUpdates;
    [ObservableProperty] private bool isDownloadingUpdate;
    [ObservableProperty] private string updateChannel = "Stable";
    [ObservableProperty] private bool checkForUpdatesOnStartup = true;
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasUpdateStatus))] private string updateStatus = string.Empty;
    [ObservableProperty] private string? updateUrl;
    [ObservableProperty] private bool hasUpdate;
    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))] private bool isCheckingUpdate;

    public bool HasUpdateStatus => !string.IsNullOrEmpty(UpdateStatus);

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private async Task CheckForUpdates()
    {
        IsCheckingUpdate = true;
        HasUpdate = false;
        UpdateStatus = Locales.Loc.T("Checking for updates…");
        try
        {
            var result = await UpdateService.CheckAsync(UpdateChannel, UpdateService.CurrentVersion);
            UpdateUrl = result.Url?.ToString();
            _updateVersion = result.Version;
            HasUpdate = result.IsNewer && !UpdateInstaller.Ready;
            UpdateStatus = UpdateInstaller.Ready ? Locales.Loc.T("Update ready. Quit Toucan to install.") : result switch
            {
                { Failed: true } => Locales.Loc.T("Couldn't check for updates. Check your connection and try again."),
                { IsNewer: true } => Locales.Loc.T("Toucan {0} is available.").Replace("{0}", result.Version, StringComparison.Ordinal),
                { Version: null } => Locales.Loc.T("No releases were found."),
                _ => Locales.Loc.T("You're up to date."),
            };
        }
        finally { IsCheckingUpdate = false; }
    }

    private bool CanCheckForUpdates() => !IsCheckingUpdate;

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task InstallUpdate(CancellationToken ct)
    {
        if (_installer is null || !HasUpdate) return;
        IsDownloadingUpdate = IsCheckingUpdate = true;
        HasUpdate = false;
        UpdateStatus = Locales.Loc.T("Downloading and verifying update…");
        try
        {
            var progress = new Progress<(long Bytes, long? Total)>(value =>
            {
                if (IsDownloadingUpdate) UpdateStatus = UpdateInstaller.ProgressText(value);
            });
            var ready = await _installer.QueueAsync(_updateVersion, progress, ct);
            HasUpdate = !ready;
            OnPropertyChanged(nameof(UpdateReady));
            UpdateStatus = ready ? Locales.Loc.T("Update ready. Quit Toucan to install.")
                : ct.IsCancellationRequested ? Locales.Loc.T("Download cancelled.")
                : _installer.Failure ?? Locales.Loc.T("Update download or verification failed.");
        }
        finally { IsDownloadingUpdate = IsCheckingUpdate = false; }
    }

    [RelayCommand]
    private void OpenUpdate() => PlatformService.OpenUrl(UpdateUrl ?? UpdateService.ReleasesUrl);
}

/// <summary>One theme color in the scheme editor: a hex value that overrides the default while it differs from it.</summary>
public sealed partial class SchemeColorItem : ObservableObject
{
    private readonly Action<SchemeColorItem> _edited;
    private bool _loading;

    public SchemeColorItem(string label, string defaultHex, Action<SchemeColorItem> edited, string storageKey)
    {
        Label = label;
        DefaultHex = defaultHex;
        StorageKey = storageKey;
        _edited = edited;
        hex = defaultHex;
        brush = global::Avalonia.Media.Brush.Parse(defaultHex);
    }

    public string Label { get; }
    public string DefaultHex { get; }
    public string StorageKey { get; }

    [ObservableProperty] private string hex;
    [ObservableProperty] private IBrush brush;
    [ObservableProperty] private bool isValid = true;
    [ObservableProperty] private bool isOverridden;

    public void Load(string? overrideHex)
    {
        _loading = true;
        Hex = overrideHex ?? DefaultHex;
        Update();
        _loading = false;
    }

    partial void OnHexChanged(string value)
    {
        Update();
        if (!_loading) _edited(this);
    }

    private void Update()
    {
        IsValid = ColorSchemeService.TryParseColor(Hex, out var color);
        if (IsValid) Brush = new SolidColorBrush(color);
        IsOverridden = IsValid && !string.Equals(ColorSchemeService.Hex(color), DefaultHex, StringComparison.OrdinalIgnoreCase);
    }

    [RelayCommand]
    private void Reset() => Hex = DefaultHex;
}
