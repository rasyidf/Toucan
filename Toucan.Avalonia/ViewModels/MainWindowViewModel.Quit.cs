using Toucan.Avalonia.Services;

namespace Toucan.Avalonia.ViewModels;

/// <summary>
/// Closing the window, and the way out when something keeps it from closing: a close that is stuck, an error while
/// closing, or errors that keep coming. "Quit now" keeps unsaved edits as a recovery draft and closes without the
/// checks that are failing.
/// </summary>
public partial class MainWindowViewModel
{
    /// <summary>This many unexpected errors within <see cref="ErrorStormWindow"/> offer to quit instead of reporting each.</summary>
    internal const int ErrorStormCount = 3;

    internal static readonly TimeSpan ErrorStormWindow = TimeSpan.FromSeconds(30);

    private readonly Queue<DateTimeOffset> _recentErrors = new();
    private bool _closeInProgress;
    private bool _errorPromptOpen;

    /// <summary>Test hook: the clock errors are timed with.</summary>
    internal Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

    /// <summary>True from a close request until it finished or was turned down.</summary>
    public bool IsClosing => _closeInProgress;

    /// <summary>Raised when the user chose to quit now: the window must close without running its checks again.</summary>
    public event EventHandler? QuitNowRequested;

    /// <summary>
    /// The window's close request. Runs the unsaved-changes check, except when an earlier close is still waiting:
    /// then that check is what is stuck, so the user is offered to quit now instead.
    /// </summary>
    /// <returns>True when the window may close.</returns>
    public async Task<bool> RequestCloseAsync()
    {
        if (_closeInProgress)
            return await OfferQuitNowAsync(Locales.Loc.T("Toucan is still trying to close."));
        _closeInProgress = true;
        try
        {
            return await TryCloseForExitAsync();
        }
        finally
        {
            _closeInProgress = false;
        }
    }

    /// <summary>
    /// Every unexpected error on the UI thread comes here. While closing it offers to quit; when errors keep coming it
    /// offers to quit once instead of a report per error; otherwise it offers the report. Never opens a second prompt
    /// while one is showing.
    /// </summary>
    public async Task OnUnexpectedErrorAsync(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var now = Clock();
        _recentErrors.Enqueue(now);
        while (_recentErrors.Count > 0 && now - _recentErrors.Peek() > ErrorStormWindow) _recentErrors.Dequeue();
        if (_errorPromptOpen) return;

        _errorPromptOpen = true;
        try
        {
            if (_closeInProgress)
                await OfferQuitNowAsync($"{Locales.Loc.T("Toucan ran into an error while closing:")} {error.Message}");
            else if (_recentErrors.Count >= ErrorStormCount)
                await OfferQuitNowAsync($"{Locales.Loc.T("Toucan keeps running into errors. The last one:")} {error.Message}");
            else
                await OfferErrorReportAsync(error);
        }
        finally
        {
            _errorPromptOpen = false;
        }
    }

    /// <summary>Asks whether to quit now; yes keeps unsaved edits as a recovery draft and raises <see cref="QuitNowRequested"/>.</summary>
    private async Task<bool> OfferQuitNowAsync(string reason)
    {
        var quit = await _messageService.ConfirmAsync(
            $"{reason}\n\n{Locales.Loc.T("Quit now? Unsaved edits are kept as a recovery draft, and Toucan offers to restore them next time. Details were written to the log.")}",
            Locales.Loc.T("Quit Toucan"), Locales.Loc.T("Quit now"), Locales.Loc.T("Keep open"));
        if (!quit) return false;
        QuitNow();
        return true;
    }

    /// <summary>Keeps unsaved edits as a recovery draft and tells the window to close without further checks.</summary>
    private void QuitNow()
    {
        try
        {
            _lifecycleService.FlushRecoveryDraft();
        }
        catch (Exception ex)
        {
            AppLogging.Error("Toucan.Close", "Could not write the recovery draft before quitting", ex);
        }
        AppLogging.Warn("Toucan.Close", "Quitting now, without the usual checks");
        QuitNowRequested?.Invoke(this, EventArgs.Empty);
    }
}
