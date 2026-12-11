using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toucan.Avalonia.Services;
using Toucan.Core.Feedback;

namespace Toucan.Avalonia.ViewModels;

/// <summary>
/// The Send Feedback dialog: the user describes a bug or an idea, previews the diagnostics, and opens a pre-filled
/// GitHub issue. Nothing is sent from the app: the browser opens and the user submits the issue themselves.
/// </summary>
public sealed partial class FeedbackViewModel : ObservableObject
{
    private readonly Func<string, Task> _setClipboard;
    private readonly Action<string> _openUrl;
    private readonly Action _openLogFolder;

    /// <param name="diagnostics">The redacted diagnostics the user may include.</param>
    /// <param name="version">The app version, filled into the issue's version field.</param>
    /// <param name="errorSummary">For a crash or unexpected error: its one-line description, used as the title. The error itself is in <paramref name="diagnostics"/>.</param>
    /// <param name="setClipboard">Test hook: replaces the clipboard.</param>
    /// <param name="openUrl">Test hook: replaces opening the browser.</param>
    /// <param name="openLogFolder">Test hook: replaces revealing the log folder.</param>
    public FeedbackViewModel(string diagnostics, string version, string? errorSummary = null,
        Func<string, Task>? setClipboard = null, Action<string>? openUrl = null, Action? openLogFolder = null)
    {
        Diagnostics = diagnostics ?? string.Empty;
        Version = version ?? string.Empty;
        IsErrorReport = !string.IsNullOrWhiteSpace(errorSummary);
        _setClipboard = setClipboard ?? PlatformService.SetClipboardTextAsync;
        _openUrl = openUrl ?? PlatformService.OpenUrl;
        _openLogFolder = openLogFolder ?? (() =>
        {
            Directory.CreateDirectory(AppLogging.Folder);
            PlatformService.RevealInFileManager(AppLogging.Folder);
        });
        if (IsErrorReport) summary = FirstLine(errorSummary!);
    }

    /// <summary>The kinds offered, in the order of <see cref="KindIndex"/>.</summary>
    public static IReadOnlyList<string> Kinds { get; } = [Locales.Loc.T("Something is not working"), Locales.Loc.T("I have an idea")];

    /// <summary>The redacted diagnostics shown in the preview.</summary>
    public string Diagnostics { get; }

    public string Version { get; }

    /// <summary>True when the dialog was opened for a crash or an unexpected error.</summary>
    public bool IsErrorReport { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Kind), nameof(IsBug), nameof(DetailsHint))] private int kindIndex;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(OpenOnGitHubCommand), nameof(CopyCommand))] private string summary = string.Empty;

    [ObservableProperty] private string details = string.Empty;

    [ObservableProperty] private bool includeDiagnostics = true;

    /// <summary>What happened after the last action, shown under the buttons.</summary>
    [ObservableProperty] private string statusText = string.Empty;

    public FeedbackKind Kind => KindIndex == 1 ? FeedbackKind.Idea : FeedbackKind.Bug;

    public bool IsBug => Kind == FeedbackKind.Bug;

    public string DetailsHint => IsBug
        ? Locales.Loc.T("What did you do, what did you expect, and what happened instead?")
        : Locales.Loc.T("What problem would this solve, and how would you like it to work?");

    /// <summary>Raised after the issue page opened, so the dialog can close.</summary>
    public event EventHandler? Submitted;

    /// <summary>The report as the user has it now.</summary>
    public FeedbackReport Report => new(Kind, Summary, Details, Version, IncludeDiagnostics && Diagnostics.Length > 0 ? Diagnostics : null);

    private bool HasSummary() => !string.IsNullOrWhiteSpace(Summary);

    /// <summary>Opens the pre-filled issue. Diagnostics too long for a link go to the clipboard, and the issue says to paste them.</summary>
    [RelayCommand(CanExecute = nameof(HasSummary))]
    private async Task OpenOnGitHub()
    {
        var link = FeedbackLink.Build(Report);
        if (link.DiagnosticsOmitted)
        {
            await _setClipboard(Diagnostics);
            StatusText = Locales.Loc.T("The diagnostics were too long for the link and were copied to the clipboard: paste them into the issue.");
        }
        _openUrl(link.Uri.AbsoluteUri);
        if (!link.DiagnosticsOmitted) Submitted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Copies the whole report as Markdown, for email or a chat.</summary>
    [RelayCommand(CanExecute = nameof(HasSummary))]
    private async Task Copy()
    {
        await _setClipboard(Report.ToMarkdown());
        StatusText = Locales.Loc.T("Report copied to the clipboard.");
    }

    [RelayCommand]
    private void OpenLogFolder() => _openLogFolder();

    private static string FirstLine(string text)
    {
        var line = text.Trim().Split('\n', 2)[0].Trim();
        return line.Length > 120 ? line[..120] + "…" : line;
    }
}
