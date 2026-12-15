using CommunityToolkit.Mvvm.Input;
using Toucan.Avalonia.Services;
using Toucan.Core.Logging;
using Toucan.Core.Plugins;
using Toucan.Core.Updates;

namespace Toucan.Avalonia.ViewModels;

/// <summary>
/// Updates as the user meets them: what changed since the last version that ran, what the new version could not read
/// and fell back on, and whether a newer release already fixes a crash.
/// </summary>
public partial class MainWindowViewModel
{
    /// <summary>How long a crash or error prompt waits for the releases list before showing without it.</summary>
    private static readonly TimeSpan s_fixLookupTimeout = TimeSpan.FromSeconds(3);

    private Uri? _releaseNotesUrl;

    /// <summary>What changed since the previous start, once <see cref="ShowStartupNotices"/> has run.</summary>
    public VersionChange? VersionChange { get; private set; }

    /// <summary>The version every report, log line and remembered crash uses, with its pre-release label (1.0.0-rc.1).</summary>
    private static string AppVersion => UpdateService.CurrentVersion;

    /// <summary>
    /// On startup, after the window is up: says that Toucan was updated, with a link to what changed, and lists in one
    /// notice what this version could not read and fell back on.
    /// </summary>
    /// <param name="change">What changed since the previous start.</param>
    /// <param name="fallbacks">The fallbacks recorded so far that no notice has listed yet.</param>
    public void ShowStartupNotices(VersionChange? change, IReadOnlyList<Fallback> fallbacks)
    {
        ArgumentNullException.ThrowIfNull(fallbacks);
        VersionChange = change;
        if (change is { Kind: VersionChangeKind.Upgrade, Previous: { } previous })
        {
            _releaseNotesUrl = UpdateService.ReleaseNotesUrl(change.Current);
            NotifyOutcome(Locales.Loc.T("Updated to Toucan {0}").Replace("{0}", change.Current, StringComparison.Ordinal),
                Locales.Loc.T("Updated from {0}. See what changed in this version.").Replace("{0}", previous, StringComparison.Ordinal),
                Toucan.Plugins.NotificationSeverity.Info, BuiltInCommands.IdFor("Help", "Release Notes"), Locales.Loc.T("What's new"));
        }
        if (fallbacks.Count == 0) return;
        var lines = string.Join("\n", fallbacks.Select(f => "• " + f));
        var lead = change?.IsNew == true
            ? Locales.Loc.T("Toucan {0} could not use some of what the previous version left:").Replace("{0}", change.Current, StringComparison.Ordinal)
            : Locales.Loc.T("Toucan could not use some of its files as they were:");
        NotifyOutcome(Locales.Loc.T("Some files were set aside"), $"{lead}\n{lines}\n{Locales.Loc.T("Details are in the log. If something is missing, send feedback.")}",
            Toucan.Plugins.NotificationSeverity.Warning, BuiltInCommands.IdFor("Help", "Send Feedback"), Locales.Loc.T("Send feedback"));
    }

    internal void ShowPluginChanges(VersionChange change, IReadOnlyList<PluginLoadResult> plugins,
        IPluginPolicy policy, IReadOnlyList<DesktopLoadResult> desktop)
    {
        if (!change.IsNew) return;
        var lines = new List<string>();
        foreach (var group in plugins.Where(p => p.Manifest is not null).GroupBy(p => p.DisplayId, StringComparer.OrdinalIgnoreCase))
        {
            // Compatibility rejection happens before hashing, so check prior trust against the saved policy.
            var plugin = group.FirstOrDefault(p => p.Status == PluginStatus.Loaded) ?? group.First();
            if (!policy.IsEnabled(group.Key) || policy.GetTrust(group.Key, plugin.ContentHash ?? string.Empty) == PluginTrustState.Untrusted)
                continue;

            string? reason;
            if (plugin.Status is PluginStatus.Rejected or PluginStatus.Failed)
                reason = plugin.Error;
            else if (plugin.Status == PluginStatus.Loaded && desktop.FirstOrDefault(d =>
                string.Equals(d.PluginId, group.Key, StringComparison.OrdinalIgnoreCase)) is { Status: not DesktopLoadStatus.Loaded } part)
                reason = Locales.Loc.T("Desktop component") + ": " + part.Error;
            else
                continue;
            lines.Add($"• {plugin.Manifest!.Name}: {reason ?? Locales.Loc.T("Could not load plugin")}");
        }
        if (lines.Count == 0) return;
        NotifyOutcome(Locales.Loc.T("Plugin issues in Toucan {0}").Replace("{0}", change.Current, StringComparison.Ordinal),
            string.Join("\n", lines), Toucan.Plugins.NotificationSeverity.Warning,
            BuiltInCommands.IdFor("Settings", "Plugins"), Locales.Loc.T("Review plugins"));
    }

    /// <summary>Help → Release Notes: what changed in the running version.</summary>
    [RelayCommand]
    private void OpenReleaseNotes() => PlatformService.OpenUrl((_releaseNotesUrl ?? UpdateService.ReleaseNotesUrl(AppVersion)).ToString());

    /// <summary>
    /// A newer release whose notes mention this crash's signature, on the user's update channel. Waits at most
    /// <see cref="s_fixLookupTimeout"/>, and gives null when offline or when no release mentions it.
    /// </summary>
    private async Task<ReleaseFix?> FindFixAsync(string? signature)
    {
        if (_releases is null || string.IsNullOrEmpty(signature)) return null;
        using var timeout = new CancellationTokenSource(s_fixLookupTimeout);
        try
        {
            var releases = await _releases.GetAsync(ct: timeout.Token);
            var fix = releases is null ? null : UpdateService.FindFix(releases, AppVersion, UpdateService.IsPreview(UpdateService.EffectiveChannel(AppOptions, AppVersion)), signature, issue: null);
            if (fix is not null) AppLogging.Info("Toucan.Update", $"{signature} is mentioned in the notes of Toucan {fix.Version}: {fix.Line}");
            return fix;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>What a crash or error prompt says when a newer release fixes it.</summary>
    private static string FixedMessage(string lead, ReleaseFix fix) =>
        $"{lead}\n\n{Locales.Loc.T("Toucan {0} fixes this:").Replace("{0}", fix.Version, StringComparison.Ordinal)} {fix.Line}\n\n"
        + Locales.Loc.T("You have {0}. Download the update from its release page.").Replace("{0}", AppVersion, StringComparison.Ordinal);

    /// <summary>
    /// Offers the release that fixes a crash: Download opens its page, Report… goes on to the feedback form, and
    /// either other answer stops asking about this crash in this version.
    /// </summary>
    /// <param name="level">Notice for a crash from the last run, which waits for open dialogs; Alert for an error just now.</param>
    /// <returns>True when the user chose to report it anyway.</returns>
    private async Task<bool> OfferFixAsync(string lead, string title, ReleaseFix fix, string? signature, DialogLevel level)
    {
        var choice = await _messageService.ChooseAsync(FixedMessage(lead, fix), title,
            Locales.Loc.T("Download"), Locales.Loc.T("Report…"), Locales.Loc.T("Not now"), level);
        if (choice == ChoiceResult.Secondary) return true;
        if (choice == ChoiceResult.Primary) PlatformService.OpenUrl(fix.Url.ToString());
        _crashStore?.Remember(signature, AppVersion, Toucan.Core.Feedback.CrashOutcome.Dismissed);
        return false;
    }

    private string? _lastInstallation;

    internal void ReportInstallation(UpdateResult result)
    {
        _lastInstallation = $"{result.From} → {result.To} ({result.Kind}): {result.Step} {result.FailedAt}".TrimEnd();
        AppLogging.Info("Toucan.Update", _lastInstallation);
        if (result.Installed(AppVersion)) return;
        var reason = (result.FailedAt ?? result.Step) switch
        {
            "skipped" => Locales.Loc.T("Another copy of Toucan was running."),
            "verify" => Locales.Loc.T("The update size or checksum is invalid."),
            "unpack" => Locales.Loc.T("Toucan could not unpack the update."),
            "setup" => Locales.Loc.T("Windows setup failed. Download the installer from the release page."),
            "preflight" or "check" => Locales.Loc.T("The new version failed its self-check."),
            "replace" => Locales.Loc.T("Toucan could not replace or start the new version."),
            _ => Locales.Loc.T("Installation did not complete. Check the log or download the release manually.")
        };
        _availableUpdateUrl = UpdateService.ReleaseNotesUrl(result.To).ToString();
        _availableVersion = result.To;
        NotifyOutcome(Locales.Loc.T("Toucan {0} was not installed").Replace("{0}", result.To, StringComparison.Ordinal),
            reason, Toucan.Plugins.NotificationSeverity.Warning, BuiltInCommands.IdFor("Help", "Download Update"), Locales.Loc.T("Retry"));
    }

    private string UpdatesReport()
    {
        var text = new System.Text.StringBuilder();
        if (_versions is not null)
            foreach (var line in _versions.Describe()) text.Append("Version: ").AppendLine(line);
        if (_lastInstallation is not null) text.Append("Installation: ").AppendLine(_lastInstallation);
        if (UpdateService.LastCheck is { } check) text.Append("Update check: ").AppendLine(check.ToString());
        foreach (var fallback in Fallbacks.Shared.All) text.Append("Fallback: ").AppendLine(fallback.ToString());
        return text.ToString().TrimEnd();
    }
}
