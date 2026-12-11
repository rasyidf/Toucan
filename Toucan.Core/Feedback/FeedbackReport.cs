using System.Globalization;
using System.Text;

namespace Toucan.Core.Feedback;

/// <summary>What the feedback is about; picks the GitHub issue form.</summary>
public enum FeedbackKind
{
    Bug,
    Idea,
}

/// <summary>
/// One piece of feedback as the user wrote it, plus the diagnostics they chose to include. The diagnostics must already
/// be redacted: this type only formats.
/// </summary>
/// <param name="Signature">For a crash: its <see cref="CrashSignature"/>, put in the title and its own field so duplicates can be found.</param>
public sealed record FeedbackReport(FeedbackKind Kind, string Summary, string Details, string? Version = null, string? Diagnostics = null, string? Signature = null)
{
    /// <summary>The issue title: the summary, led by the crash signature when there is one.</summary>
    public string Title
    {
        get
        {
            var summary = Summary.Trim();
            if (string.IsNullOrEmpty(Signature) || summary.Contains(Signature, StringComparison.Ordinal)) return summary;
            return summary.Length == 0 ? $"[{Signature}]" : $"[{Signature}] {summary}";
        }
    }

    /// <summary>The whole report as Markdown, for the clipboard.</summary>
    public string ToMarkdown()
    {
        var text = new StringBuilder();
        text.Append("## ").AppendLine(Title.Length == 0 ? (Kind == FeedbackKind.Bug ? "Bug report" : "Idea") : Title);
        if (!string.IsNullOrWhiteSpace(Version)) text.AppendLine().Append("**Version:** ").AppendLine(Version);
        if (!string.IsNullOrWhiteSpace(Signature)) text.AppendLine().Append("**Crash signature:** ").AppendLine(Signature);
        if (!string.IsNullOrWhiteSpace(Details)) text.AppendLine().AppendLine(Details.Trim());
        if (!string.IsNullOrWhiteSpace(Diagnostics))
            text.AppendLine().AppendLine("<details><summary>Diagnostics</summary>").AppendLine().AppendLine("```").AppendLine(Diagnostics.Trim()).AppendLine("```").AppendLine("</details>");
        return text.ToString();
    }
}

/// <summary>The link that opens a pre-filled issue, and whether the diagnostics had to be left out of it.</summary>
public sealed record FeedbackLink(Uri Uri, bool DiagnosticsOmitted)
{
    /// <summary>Where issues are filed.</summary>
    public const string NewIssueUrl = "https://github.com/rasyidf/Toucan/issues/new";

    /// <summary>Browsers and GitHub reject much longer URLs; past this the diagnostics go to the clipboard instead.</summary>
    public const int MaxLength = 8000;

    /// <summary>Put in the diagnostics field when they did not fit in the link.</summary>
    public const string PastePlaceholder = "Diagnostics were copied to the clipboard: paste them here.";

    /// <summary>
    /// Builds the issue link: the matching issue form (<c>bug_report.yml</c> or <c>feature_request.yml</c>) with its
    /// fields filled in by id. The ids must match the forms in <c>.github/ISSUE_TEMPLATE</c>.
    /// </summary>
    public static FeedbackLink Build(FeedbackReport report, int maxLength = MaxLength)
    {
        ArgumentNullException.ThrowIfNull(report);
        var title = report.Title;
        var details = report.Details.Trim();
        var fields = new List<(string Key, string Value)>
        {
            ("template", report.Kind == FeedbackKind.Bug ? "bug_report.yml" : "feature_request.yml"),
        };
        if (title.Length > 0) fields.Add(("title", title));
        if (report.Kind == FeedbackKind.Bug)
        {
            if (details.Length > 0) fields.Add(("what-happened", details));
            if (!string.IsNullOrWhiteSpace(report.Version)) fields.Add(("version", report.Version));
            if (!string.IsNullOrWhiteSpace(report.Signature)) fields.Add(("signature", report.Signature));
        }
        else if (details.Length > 0)
        {
            fields.Add(("problem", details));
        }

        var withoutDiagnostics = Compose(fields);
        if (string.IsNullOrWhiteSpace(report.Diagnostics)) return new FeedbackLink(withoutDiagnostics, false);

        // Ideas have no diagnostics field, so they go at the end of the description.
        var key = report.Kind == FeedbackKind.Bug ? "diagnostics" : "problem";
        var full = Compose(WithField(fields, key, report.Diagnostics.Trim()));
        if (full.AbsoluteUri.Length <= maxLength) return new FeedbackLink(full, false);
        return new FeedbackLink(Compose(WithField(fields, key, PastePlaceholder)), true);
    }

    private static List<(string Key, string Value)> WithField(List<(string Key, string Value)> fields, string key, string value)
    {
        var copy = new List<(string Key, string Value)>(fields);
        var index = copy.FindIndex(f => f.Key == key);
        if (index < 0) copy.Add((key, value));
        else copy[index] = (key, copy[index].Value + "\n\n" + value);
        return copy;
    }

    private static Uri Compose(IEnumerable<(string Key, string Value)> fields)
    {
        var query = string.Join('&', fields.Select(f => string.Create(CultureInfo.InvariantCulture, $"{f.Key}={Uri.EscapeDataString(f.Value)}")));
        return new Uri(NewIssueUrl + "?" + query);
    }
}
