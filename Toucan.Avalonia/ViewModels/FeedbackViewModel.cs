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
    private readonly Func<string, CancellationToken, Task<KnownIssue?>>? _findKnownIssue;

    /// <param name="diagnostics">The redacted diagnostics the user may include.</param>
    /// <param name="version">The app version, filled into the issue's version field.</param>
    /// <param name="errorSummary">For a crash or unexpected error: its one-line description, used as the title. The error itself is in <paramref name="diagnostics"/>.</param>
    /// <param name="setClipboard">Test hook: replaces the clipboard.</param>
    /// <param name="openUrl">Test hook: replaces opening the browser.</param>
    /// <param name="openLogFolder">Test hook: replaces revealing the log folder.</param>
    /// <param name="signature">For a crash or unexpected error: its <see cref="CrashSignature"/>, put in the issue title so duplicates can be found.</param>
    /// <param name="findKnownIssue">Looks up an existing issue for <paramref name="signature"/>; see <see cref="StartKnownIssueCheck"/>.</param>
    public FeedbackViewModel(string diagnostics, string version, string? errorSummary = null,
        Func<string, Task>? setClipboard = null, Action<string>? openUrl = null, Action? openLogFolder = null,
        string? signature = null, Func<string, CancellationToken, Task<KnownIssue?>>? findKnownIssue = null)
    {
        Signature = string.IsNullOrWhiteSpace(signature) ? null : signature;
        _findKnownIssue = findKnownIssue;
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

    /// <summary>The crash signature, or null for ordinary feedback.</summary>
    public string? Signature { get; }

    /// <summary>An issue on GitHub that already reports this crash, once the check found one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasKnownIssue), nameof(KnownIssueTitle), nameof(KnownIssueText))]
    private KnownIssue? knownIssue;

    /// <summary>True while GitHub is being asked about the signature.</summary>
    [ObservableProperty] private bool isCheckingKnownIssue;

    public bool HasKnownIssue => KnownIssue is not null;

    /// <summary>"Already reported as #42", or for a closed issue "Reported before as #42".</summary>
    public string KnownIssueTitle => KnownIssue switch
    {
        null => string.Empty,
        { IsOpen: true } k => $"{Locales.Loc.T("Already reported as")} #{k.Number}",
        var k => $"{Locales.Loc.T("Reported before as")} #{k.Number}",
    };

    public string KnownIssueText => KnownIssue switch
    {
        null => string.Empty,
        { IsOpen: true } => Locales.Loc.T("Add to that issue instead of opening a new one: your report is copied, paste it as a comment."),
        _ => Locales.Loc.T("That issue is closed, so it may be fixed in a newer version. If you are up to date, add to it: your report is copied, paste it as a comment."),
    };

    /// <summary>The running or finished known-issue check; completed when there is nothing to check.</summary>
    public Task KnownIssueCheck { get; private set; } = Task.CompletedTask;

    [ObservableProperty][NotifyPropertyChangedFor(nameof(Kind), nameof(IsBug), nameof(DetailsHint))] private int kindIndex;

    [ObservableProperty][NotifyCanExecuteChangedFor(nameof(OpenOnGitHubCommand), nameof(CopyCommand))] private string summary = string.Empty;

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

    /// <summary>Raised when the user reported the problem: opened a new or existing issue, or copied the report.</summary>
    public event EventHandler? Reported;

    /// <summary>The report as the user has it now.</summary>
    public FeedbackReport Report => new(Kind, Summary, Details, Version, IncludeDiagnostics && Diagnostics.Length > 0 ? Diagnostics : null, Signature);

    /// <summary>
    /// Asks GitHub whether the crash is already reported, in the background; the dialog shows the issue when it is found.
    /// Only the signature is sent. Does nothing for ordinary feedback or when no lookup was given.
    /// </summary>
    public Task StartKnownIssueCheck(CancellationToken ct = default)
    {
        if (Signature is null || _findKnownIssue is null) return KnownIssueCheck;
        return KnownIssueCheck = CheckAsync(Signature, _findKnownIssue, ct);
    }

    private async Task CheckAsync(string signature, Func<string, CancellationToken, Task<KnownIssue?>> find, CancellationToken ct)
    {
        IsCheckingKnownIssue = true;
        try
        {
            KnownIssue = await find(signature, ct);
        }
        catch (OperationCanceledException)
        {
            // The dialog closed first.
        }
        finally
        {
            IsCheckingKnownIssue = false;
        }
    }

    /// <summary>Copies the report as Markdown and opens the existing issue, where the user pastes it as a comment.</summary>
    [RelayCommand]
    private async Task OpenKnownIssue()
    {
        if (KnownIssue is null) return;
        await _setClipboard(Report.ToMarkdown());
        _openUrl(KnownIssue.Url.AbsoluteUri);
        Reported?.Invoke(this, EventArgs.Empty);
        Submitted?.Invoke(this, EventArgs.Empty);
    }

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
        Reported?.Invoke(this, EventArgs.Empty);
        if (!link.DiagnosticsOmitted) Submitted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Copies the whole report as Markdown, for email or a chat.</summary>
    [RelayCommand(CanExecute = nameof(HasSummary))]
    private async Task Copy()
    {
        await _setClipboard(Report.ToMarkdown());
        StatusText = Locales.Loc.T("Report copied to the clipboard.");
        Reported?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void OpenLogFolder() => _openLogFolder();

    private static string FirstLine(string text)
    {
        var line = text.Trim().Split('\n', 2)[0].Trim();
        return line.Length > 120 ? line[..120] + "…" : line;
    }
}
