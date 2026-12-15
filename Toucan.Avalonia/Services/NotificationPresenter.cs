using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using Avalonia.Threading;
using Toucan.Avalonia.Locales;
using Toucan.Core.Commands;
using Toucan.Core.Plugins;
using Toucan.Plugins;

namespace Toucan.Avalonia.Services;

/// <summary>Shows what plugins (and the host) notify as toasts in the main window. Clicking a toast that offers an action runs it.</summary>
internal sealed class NotificationPresenter : IDisposable
{
    private readonly INotificationCenter _center;
    private readonly ICommandRegistry _commands;
    private readonly WindowNotificationManager _manager;
    private readonly ViewModels.MainWindowViewModel? _main;
    private StackPanel? _progressPanel;

    public NotificationPresenter(Window window, INotificationCenter center, ICommandRegistry commands)
    {
        _main = window.DataContext as ViewModels.MainWindowViewModel;
        _center = center;
        _commands = commands;
        _manager = new WindowNotificationManager(window) { Position = NotificationPosition.BottomRight, MaxItems = 4 };
        _center.Notified += OnNotified;
        _commands.RunChanged += OnRunChanged;
    }

    public void Dispose()
    {
        _center.Notified -= OnNotified;
        _commands.RunChanged -= OnRunChanged;
    }

    private void OnRunChanged(object? sender, CommandRunEventArgs e)
    {
        if (e.Run.Status != CommandRunStatus.Failed) return;
        _center.Publish(_commands.Find(e.Run.CommandId)?.PluginId ?? "toucan", new PluginNotification
        {
            Title = _commands.GetTitle(e.Run.CommandId),
            Message = e.Run.Error,
            Severity = NotificationSeverity.Error,
            ActionCommandId = BuiltInCommands.IdFor("Settings", "Preferences"),
            ActionLabel = Loc.T("Preferences")
        });
    }

    private void OnNotified(object? sender, HostNotificationEventArgs e)
    {
        // Always after the current layout pass: a toast raised while the window is still being built (a plugin notifying during
        // startup) would otherwise be shown before the notification host is attached and be lost.
        Dispatcher.UIThread.Post(() => Show(e.Notification), DispatcherPriority.Background);
    }

    internal void Show(HostNotification notification)
    {
        var content = notification.Content;
        if (_main is not null && notification.Source == "toucan" &&
            content.ActionCommandId == BuiltInCommands.IdFor("Help", "Cancel Update"))
        {
            if (!_main.DownloadUpdateCommand.IsRunning) return;
            var progress = new TextBlock();
            progress.Bind(TextBlock.TextProperty, new global::Avalonia.Data.Binding(nameof(_main.StatusText)) { Source = _main });
            var panel = new StackPanel
            {
                Spacing = 5,
                Children =
            {
                new TextBlock { Text = content.Title }, progress,
                new Button { Content = content.ActionLabel, Command = _main.DownloadUpdateCancelCommand }
            }
            };
            _manager.Show(panel, NotificationType.Information, TimeSpan.Zero);
            _progressPanel = panel;
            return;
        }
        if (_progressPanel is not null && notification.Source == "toucan" &&
            (content.ActionCommandId == BuiltInCommands.IdFor("Help", "Restart Update") ||
             content.ActionCommandId == BuiltInCommands.IdFor("Help", "Download Update")))
        {
            _manager.Close(_progressPanel);
            _progressPanel = null;
        }
        var message = content.Message ?? string.Empty;
        Action? onClick = null;
        if (content.ActionCommandId is { Length: > 0 } commandId)
        {
            var label = content.ActionLabel is { Length: > 0 } l ? l : Loc.T("Open");
            message = string.IsNullOrEmpty(message) ? label : $"{message}{Environment.NewLine}{label}";
            onClick = () => _ = _commands.ExecuteAsync(commandId);
        }

        var type = content.Severity switch
        {
            NotificationSeverity.Success => NotificationType.Success,
            NotificationSeverity.Warning => NotificationType.Warning,
            NotificationSeverity.Error => NotificationType.Error,
            _ => NotificationType.Information,
        };
        // Errors and sticky notifications stay until dismissed; the rest go away by themselves.
        var expiration = content.Sticky ? TimeSpan.Zero : content.Severity == NotificationSeverity.Error ? TimeSpan.FromSeconds(12) : TimeSpan.FromSeconds(5);
        _manager.Show(new Notification(content.Title, message, type, expiration, onClick));
    }
}
