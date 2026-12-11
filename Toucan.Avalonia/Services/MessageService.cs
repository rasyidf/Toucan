using Avalonia.Threading;
using FluentAvalonia.UI.Controls;
using Toucan.Core.Contracts;

namespace Toucan.Avalonia.Services;

/// <summary>Three-way result for Save/Discard/Cancel style prompts.</summary>
public enum ChoiceResult
{
    Primary,
    Secondary,
    Cancel
}

/// <summary>
/// Async message boxes for the Avalonia UI. Avalonia dialogs are asynchronous, so view models
/// use these methods instead of the synchronous <see cref="IMessageService"/> contract.
/// </summary>
/// <remarks>
/// Each method takes a <see cref="DialogLevel"/>. Message boxes are alerts by default and open above any dialog; pass
/// <see cref="DialogLevel.Notice"/> for a prompt the app raises on its own, so it waits until no dialog is open.
/// </remarks>
public interface IAsyncMessageService : IMessageService
{
    /// <summary>Shows a message with an OK button.</summary>
    Task ShowMessageAsync(string message, string title = "Info", DialogLevel level = DialogLevel.Alert);

    /// <summary>Asks a yes/no question. True when the user chose <paramref name="yesText"/>.</summary>
    Task<bool> ConfirmAsync(string message, string title = "Confirm", string yesText = "Yes", string noText = "No", DialogLevel level = DialogLevel.Alert);

    /// <summary>Offers two choices and Cancel.</summary>
    Task<ChoiceResult> ChooseAsync(string message, string title, string primaryText, string secondaryText, string cancelText = "Cancel",
        DialogLevel level = DialogLevel.Alert);
}

/// <summary>
/// Message boxes built on FluentAvalonia's <see cref="FAContentDialog"/>, which renders as an overlay
/// inside the owning window on every platform. They open through the <see cref="DialogManager"/>, above the top open
/// dialog.
/// </summary>
public sealed class MessageService(DialogManager dialogs) : IAsyncMessageService
{
    public void ShowMessage(string message, string title = "Info")
    {
        _ = ShowMessageAsync(message, title);
    }

    /// <summary>
    /// Synchronous confirmation for callers that cannot await. Runs a nested dispatcher frame
    /// until the dialog closes. Prefer <see cref="ConfirmAsync"/>.
    /// </summary>
    public bool ShowConfirmation(string message, string title = "Confirm")
    {
        var task = ConfirmAsync(message, title);
        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();
            _ = task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
            Dispatcher.UIThread.PushFrame(frame);
        }
        return task.IsCompletedSuccessfully && task.Result;
    }

    public async Task ShowMessageAsync(string message, string title = "Info", DialogLevel level = DialogLevel.Alert)
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = BuildContent(message),
            CloseButtonText = "OK",
            DefaultButton = FAContentDialogButton.Close
        };
        await ShowAsync(dialog, level);
    }

    public async Task<bool> ConfirmAsync(string message, string title = "Confirm", string yesText = "Yes", string noText = "No",
        DialogLevel level = DialogLevel.Alert)
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = BuildContent(message),
            PrimaryButtonText = yesText,
            CloseButtonText = noText,
            DefaultButton = FAContentDialogButton.Primary
        };
        return await ShowAsync(dialog, level) == FAContentDialogResult.Primary;
    }

    public async Task<ChoiceResult> ChooseAsync(string message, string title, string primaryText, string secondaryText, string cancelText = "Cancel",
        DialogLevel level = DialogLevel.Alert)
    {
        var dialog = new FAContentDialog
        {
            Title = title,
            Content = BuildContent(message),
            PrimaryButtonText = primaryText,
            SecondaryButtonText = secondaryText,
            CloseButtonText = cancelText,
            DefaultButton = FAContentDialogButton.Primary
        };
        return await ShowAsync(dialog, level) switch
        {
            FAContentDialogResult.Primary => ChoiceResult.Primary,
            FAContentDialogResult.Secondary => ChoiceResult.Secondary,
            _ => ChoiceResult.Cancel
        };
    }

    private static global::Avalonia.Controls.TextBlock BuildContent(string message) => new()
    {
        Text = message,
        TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
        MaxWidth = 460
    };

    private async Task<FAContentDialogResult> ShowAsync(FAContentDialog dialog, DialogLevel level)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            return await Dispatcher.UIThread.InvokeAsync(() => ShowAsync(dialog, level));
        }

        return await dialogs.ShowAsync(level, null, owner =>
        {
            var host = DialogOwner.WindowFor(owner, dialogs);
            return (new OverlayDialogHandle(host), host != null ? dialog.ShowAsync(host) : dialog.ShowAsync());
        });
    }
}
