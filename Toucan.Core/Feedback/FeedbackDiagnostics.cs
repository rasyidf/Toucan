using System.Text;
using Toucan.Core.Logging;
using Toucan.Core.Plugins;

namespace Toucan.Core.Feedback;

/// <summary>Collects what a feedback report may include: the diagnostics report, the end of the newest log and the crash being reported.</summary>
public static class FeedbackDiagnostics
{
    /// <summary>How many log lines a report includes.</summary>
    public const int LogLines = 100;

    /// <summary>The redacted text the user previews and may include.</summary>
    /// <param name="appVersion">The desktop app's version; the report already names the Core version.</param>
    /// <param name="crash">The crash or unexpected error being reported, if any.</param>
    /// <param name="updates">Versions that ran here, the last update check and what fell back, one per line.</param>
    public static string Build(IDiagnosticsService diagnostics, IPluginCatalog? catalog, string logFolder, string? appVersion = null, string? crash = null, string? updates = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        var text = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(appVersion)) text.Append("App: ").AppendLine(appVersion);
        text.Append(diagnostics.BuildReport(catalog).TrimEnd()).AppendLine();

        if (!string.IsNullOrWhiteSpace(updates))
            text.AppendLine().AppendLine("Updates").AppendLine(updates.Trim());

        if (!string.IsNullOrWhiteSpace(crash))
            text.AppendLine().AppendLine("Error").AppendLine(crash.Trim());

        var log = LogFolder.Recent(logFolder, LogLines);
        if (log.Length > 0)
            text.AppendLine().AppendLine($"Log (last {LogLines} lines)").AppendLine(log);

        // Each part was redacted when written, but secrets registered since then are masked only now.
        return diagnostics.Redact(text.ToString().TrimEnd());
    }
}
