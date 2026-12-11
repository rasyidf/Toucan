using System.Globalization;
using Avalonia.Controls;
using Toucan.Avalonia.Views.Dialogs;
using Toucan.Plugins;
using Toucan.Plugins.Desktop;

namespace Toucan.Avalonia.Services;

/// <summary>Application services handed to plugin views.</summary>
/// <param name="dialogs">Opens plugin dialogs with the app's own; tests that pass none get a manager of their own.</param>
internal sealed class DesktopHost(DesktopContributions contributions, IPluginWorkspace workspace, DialogManager? dialogs = null) : IDesktopHost
{
    private readonly DialogManager _dialogs = dialogs ?? new DialogManager();

    public CultureInfo Culture => CultureInfo.CurrentUICulture;

    /// <summary>
    /// Opens a plugin's dialog as a task dialog. A dialog the plugin already has open comes forward instead. With no
    /// window open yet, it waits for one, like a notice.
    /// </summary>
    public async Task<bool> ShowDialogAsync(string dialogId, object? parameter = null)
    {
        if (contributions.FindDialog(dialogId) is not { } entry) return false;

        var title = LocalizedText.Pick(entry.Contribution.LocalizedTitles, entry.Contribution.Title, Culture);
        await _dialogs.ShowAsync(DialogLevel.Task, $"plugin:{dialogId}", owner =>
        {
            var window = new PluginDialogWindow(title, entry.Contribution.CreateContent(workspace, parameter), entry.Contribution.Width, entry.Contribution.Height);
            return (new WindowDialogHandle(window), window.ShowDialog<bool?>(DialogOwner.RequireWindowFor(owner, _dialogs)));
        });
        return true;
    }
}
