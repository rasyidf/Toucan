using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Avalonia.Platform.Storage;
using FluentAvalonia.UI.Controls;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.ViewModels;
using Toucan.Avalonia.Locales;
using Toucan.Avalonia.Views.Panels;
using Toucan.Core.Services;

namespace Toucan.Avalonia.Views;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _vm;
    private readonly Dictionary<string, Control> _panelCache = [];
    private bool _closeConfirmed;

    private readonly DialogManager _dialogs;
    private ColumnDefinition LeftColumn => Workspace.ColumnDefinitions[0];
    private ColumnDefinition RightColumn => Workspace.ColumnDefinitions[4];

    /// <param name="dialogs">The dialogs that block this window; the app passes the one its dialog services use. Tests
    /// that pass none get a manager of their own.</param>
    public MainWindow(MainWindowViewModel viewModel, StatusBarViewModel statusBar, DialogManager? dialogs = null)
    {
        InitializeComponent();
        _vm = viewModel;
        _vm.QuitNowRequested += OnQuitNowRequested;
        _dialogs = dialogs ?? new DialogManager();
        WindowDialogs.Attach(this, _dialogs);
        Activated += OnActivated;

        DataContext = _vm;
        StatusBar.DataContext = statusBar;
        StatusBar.MainViewModel = _vm;

        var registry = SidePanelRegistry.Instance;
        LeftActivityBar.Panels = registry.LeftSlotPanels;
        RightActivityBar.Panels = registry.RightSlotPanels;
        registry.PropertyChanged += OnRegistryChanged;
        PanelService.Instance.PropertyChanged += OnPanelServiceChanged;

        LeftColumn.Width = new GridLength(PanelService.Instance.SidebarWidth);
        RightColumn.Width = new GridLength(PanelService.Instance.InspectorWidth);
        UpdateSlotVisibility();
        ShowLeftPanel(registry.ActiveLeftPanel?.Id);
        ShowRightPanel(registry.ActiveRightPanel?.Id);

        UseUnifiedTitleBar();
        MacWindowCorners.Attach(this);
        TopBar.LayoutUpdated += (_, _) => UpdateTitleBarLayout();
        Workspace.SizeChanged += (_, _) => FitSidePanels();
        // Clip the content as well as the outline: collapsing either panel brings
        // the editor background directly against these rounded corners.
        WorkspaceContent.SizeChanged += (_, e) => WorkspaceContent.Clip =
            new RectangleGeometry(new Rect(e.NewSize), 8, 8);

        MainMenu.Attach(this, _vm, MenuHost);
        Palette.CommandSource = () => MainMenu.PaletteCommands(this, _vm);
        Palette.AnchorSource = () => PalettePill.TranslatePoint(default, Palette) is { } origin ? new Rect(origin, PalettePill.Bounds.Size) : null;
        KeybindingService.Apply(this, _vm, MainMenu.NativeGestures);
        BindChromeCommands();
        void OnToolbarCommandsChanged(object? sender, EventArgs e) => global::Avalonia.Threading.Dispatcher.UIThread.Post(_vm.RefreshContributedToolbar);
        var toolbarRegistry = KeybindingService.Registry;
        toolbarRegistry.CommandsChanged += OnToolbarCommandsChanged;
        Closed += (_, _) => toolbarRegistry.CommandsChanged -= OnToolbarCommandsChanged;
        // After Apply: the built-in commands are registered there, so the shortcut can be looked up.
        PaletteShortcut.Text = KeybindingService.GestureFor("Command Palette")?.ToString("p", null);
        // A reassigned shortcut takes effect at once. Posted after the menu's own rebuild, which decides the native gestures.
        void OnShortcutsChanged(object? sender, global::Toucan.Core.Commands.ShortcutChangedEventArgs e) => global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            PaletteShortcut.Text = KeybindingService.GestureFor("Command Palette")?.ToString("p", null);
            KeybindingService.Refresh(this, MainMenu.NativeGestures);
        });
        var shortcutRegistry = KeybindingService.Registry;
        shortcutRegistry.ShortcutsChanged += OnShortcutsChanged;
        Closed += (_, _) => shortcutRegistry.ShortcutsChanged -= OnShortcutsChanged;
        AddHandler(KeyDownEvent, (_, e) => KeybindingService.HandleZenKeys(this, e, _vm), RoutingStrategies.Tunnel);

        _vm.FocusSearchRequested += (_, _) => Editor.FocusFilter();

        // Drop a folder (or a file inside one) onto the window to open it.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = e.DataTransfer.TryGetFiles() is { Length: > 0 } ? DragDropEffects.Copy : DragDropEffects.None);
        AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            var path = e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath();
            if (!string.IsNullOrEmpty(path)) await _vm.OpenProjectAsync(path);
        });
        _vm.FullscreenRequested += (_, _) =>
            WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
    }

    // The chrome's buttons run the same registry commands as the menu, the palette and the shortcuts, so they follow a reassigned
    // shortcut, a plugin's disabling of a command and the command's own availability, and a plugin can never be offered less.
    private void BindChromeCommands()
    {
        var registry = KeybindingService.Registry;
        void Bind(Button button, string category, string action) =>
            button.Command = RegistryCommand.For(registry, BuiltInCommands.IdFor(category, action));
        Bind(SaveStateButton, "File", "Save");
        Bind(PalettePill, "View", "Command Palette");
        Bind(ModeEditor, "View", "Editor Mode");
        Bind(ModeReview, "View", "Review Mode");
        Bind(ModeAudit, "View", "Audit Mode");
        Bind(ToggleLeftButton, "View", "Toggle Left Panel");
        Bind(ToggleRightButton, "View", "Toggle Right Panel");
        Bind(RailSettings, "Settings", "Preferences");
    }

    /// <summary>
    /// Draw the top bar into the title bar area (like VS Code / Claude) with the window controls overlaid, instead of a separate
    /// native title bar above it: the traffic lights on the left on macOS, the minimize, maximize and close buttons on the right
    /// on Windows and Linux.
    /// </summary>
    private void UseUnifiedTitleBar()
    {
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaTitleBarHeightHint = 40;

        TopBar.MinHeight = 40;
        if (!PlatformService.IsMacOS) UseOwnWindowButtons();
        // No native title shows the app name any more, so the top bar carries it on every platform.
        TitleBarBrand.IsVisible = true;
        if (!PlatformService.IsMacOS)
        {
            // macOS drags the title bar natively. Elsewhere the empty part of the bar is the drag area (it needs a background to be
            // hit-testable) and the controls on it are marked so they keep receiving clicks.
            TopBar.Background = Brushes.Transparent;
            WindowDecorationProperties.SetElementRole(TopBar, WindowDecorationsElementRole.TitleBar);
            foreach (Control control in new Control[] { MenuHost, SaveStateButton, PalettePill, TitleBarTrailing })
                WindowDecorationProperties.SetElementRole(control, WindowDecorationsElementRole.User);
        }

        void UpdateInsets()
        {
            var (leading, trailing) = PlatformService.TitleBarInsets(PlatformService.IsMacOS, WindowState == WindowState.FullScreen);
            TitleBarLeading.Margin = new Thickness(leading, 0, 0, 0);
            TitleBarTrailing.Margin = new Thickness(0, 0, trailing, 0);
            ZenView.SetTitleBarInset(leading, trailing); // Zen mode covers the top bar, so it needs the same clearance
            UpdateTitleBarLayout();
        }
        UpdateInsets();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty) UpdateInsets();
            // Maximized Windows windows extend past the screen edge by the frame; keep the content on screen.
            else if (e.Property == OffScreenMarginProperty) RootGrid.Margin = OffScreenMargin;
        };
    }

    /// <summary>
    /// Windows and Linux: no system title bar (the window keeps only its border) so nothing draws a title or icon over the menu;
    /// the top bar carries minimize, maximize/restore and close buttons instead.
    /// </summary>
    private void UseOwnWindowButtons()
    {
        // WSLg's compositor wraps a bordered X11 window in a second frame and an offset shadow, so there the window draws no border.
        WindowDecorations = PlatformService.IsWslg
            ? global::Avalonia.Controls.WindowDecorations.None
            : global::Avalonia.Controls.WindowDecorations.BorderOnly;
        if (PlatformService.IsWslg) UseManualMoveAndResize();
        CaptionButtons.IsVisible = true;
        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaximizeButton.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        CloseButton.Click += (_, _) => Close();

        void Sync()
        {
            var maximized = WindowState == WindowState.Maximized;
            MaximizeGlyph.IsVisible = !maximized;
            RestoreGlyph.IsVisible = maximized;
            ToolTip.SetTip(MaximizeButton, Loc.T(maximized ? "Restore" : "Maximize"));
            CaptionButtons.IsVisible = WindowState != WindowState.FullScreen;
        }
        Sync();
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) Sync(); };
    }

    /// <summary>
    /// Without a window border the window manager offers no edges to resize and no title bar to drag, so the window does both
    /// itself: a press near an edge resizes, a press on an empty part of the top bar moves, and a double click there maximizes.
    /// </summary>
    private void UseManualMoveAndResize()
    {
        const double grip = 6;

        WindowEdge? EdgeAt(Point p)
        {
            if (WindowState != WindowState.Normal) return null;
            bool l = p.X < grip, r = p.X > Bounds.Width - grip, t = p.Y < grip, b = p.Y > Bounds.Height - grip;
            return (t, b, l, r) switch
            {
                (true, _, true, _) => WindowEdge.NorthWest,
                (true, _, _, true) => WindowEdge.NorthEast,
                (_, true, true, _) => WindowEdge.SouthWest,
                (_, true, _, true) => WindowEdge.SouthEast,
                (true, _, _, _) => WindowEdge.North,
                (_, true, _, _) => WindowEdge.South,
                (_, _, true, _) => WindowEdge.West,
                (_, _, _, true) => WindowEdge.East,
                _ => null,
            };
        }

        static StandardCursorType CursorFor(WindowEdge? edge) => edge switch
        {
            WindowEdge.NorthWest => StandardCursorType.TopLeftCorner,
            WindowEdge.NorthEast => StandardCursorType.TopRightCorner,
            WindowEdge.SouthWest => StandardCursorType.BottomLeftCorner,
            WindowEdge.SouthEast => StandardCursorType.BottomRightCorner,
            WindowEdge.North => StandardCursorType.TopSide,
            WindowEdge.South => StandardCursorType.BottomSide,
            WindowEdge.West => StandardCursorType.LeftSide,
            WindowEdge.East => StandardCursorType.RightSide,
            _ => StandardCursorType.Arrow,
        };

        // Only the bar itself and its layout panels count as empty space; anything else on it is a control.
        bool OnEmptyTopBar(object? source) =>
            source == TopBar || source == TitleBarLayout || source == TitleBarLeading || source == TitleBarTrailing || source == TitleBarBrand
            || (source is Visual v && v.GetVisualParent() == TitleBarBrand);

        // The window manager's own resize (BeginResizeDrag) only grows the bottom edge under WSLg, so resizing is done here:
        // the pointer is captured and every move sets the size, and the position for the top and left edges, from where the
        // drag started in screen pixels.
        WindowEdge? resizing = null;
        PixelPoint startPointer = default, startPosition = default;
        Size startSize = default;

        AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (resizing is { } edge)
            {
                var scale = RenderScaling;
                var now = this.PointToScreen(e.GetPosition(this));
                double dx = (now.X - startPointer.X) / scale, dy = (now.Y - startPointer.Y) / scale;
                bool west = edge is WindowEdge.West or WindowEdge.NorthWest or WindowEdge.SouthWest;
                bool east = edge is WindowEdge.East or WindowEdge.NorthEast or WindowEdge.SouthEast;
                bool north = edge is WindowEdge.North or WindowEdge.NorthWest or WindowEdge.NorthEast;
                bool south = edge is WindowEdge.South or WindowEdge.SouthWest or WindowEdge.SouthEast;

                var width = west ? startSize.Width - dx : east ? startSize.Width + dx : startSize.Width;
                var height = north ? startSize.Height - dy : south ? startSize.Height + dy : startSize.Height;
                width = Math.Max(MinWidth, width);
                height = Math.Max(MinHeight, height);
                // Anchor the opposite edge: the top or left edge moves by however much the size actually changed.
                var x = west ? startPosition.X + (int)Math.Round((startSize.Width - width) * scale) : startPosition.X;
                var y = north ? startPosition.Y + (int)Math.Round((startSize.Height - height) * scale) : startPosition.Y;

                if (west || north) Position = new PixelPoint(x, y);
                Width = width;
                Height = height;
                e.Handled = true;
                return;
            }
            var hover = EdgeAt(e.GetPosition(this));
            Cursor = hover is null ? null : new Cursor(CursorFor(hover));
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (EdgeAt(e.GetPosition(this)) is { } edge)
            {
                resizing = edge;
                startPointer = this.PointToScreen(e.GetPosition(this));
                startPosition = Position;
                startSize = ClientSize;
                e.Pointer.Capture(this);
                e.Handled = true;
            }
            else if (OnEmptyTopBar(e.Source))
            {
                if (e.ClickCount == 2)
                    WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                else
                    BeginMoveDrag(e);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        void EndResize(PointerEventArgs e)
        {
            if (resizing is null) return;
            resizing = null;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
        AddHandler(PointerReleasedEvent, (_, e) => EndResize(e), RoutingStrategies.Tunnel, handledEventsToo: true);
        PointerCaptureLost += (_, _) => resizing = null;
    }

    private void UpdateTitleBarLayout()
    {
        // Both sides size to their content. The search pill sits centered in the window when both sides leave room for it, and
        // otherwise in the space between them (never narrower than 180), so nothing is clipped or overlapped at any width.
        var leading = TitleBarLeading.DesiredSize.Width;
        var trailing = TitleBarTrailing.DesiredSize.Width;

        // The menu folds into "…" rather than overlap the search pill and the controls on the right.
        var beside = leading - MenuHost.DesiredSize.Width;
        var menuRoom = Math.Max(0, TitleBarLayout.Bounds.Width - beside - trailing - 220 - 32);
        if (double.IsInfinity(MenuHost.MaxWidth) || Math.Abs(MenuHost.MaxWidth - menuRoom) > 0.5) MenuHost.MaxWidth = menuRoom;

        var total = TitleBarLayout.Bounds.Width;
        var free = total - leading - trailing - 32;
        var wing = Math.Max(leading, trailing) + 16;
        var centeredWidth = total - 2 * wing;
        var width = Math.Clamp(centeredWidth >= 260 ? centeredWidth : Math.Min(free, 280), 180, 500);
        var left = (total - width) / 2 - leading;
        if (left < 16 || (total + width) / 2 + 16 > total - trailing) left = 16 + Math.Max(0, (free - width) / 2);
        if (Math.Abs(PalettePill.Width - width) > 0.5) PalettePill.Width = width;
        if (Math.Abs(PalettePill.Margin.Left - left) > 0.5) PalettePill.Margin = new Thickness(left, 0, 0, 0);
    }

    private void FitSidePanels()
    {
        if (Workspace.Bounds.Width <= 0) return;
        var left = LeftPanelHost.IsVisible ? LeftColumn.Width.Value : 0;
        var right = RightPanelHost.IsVisible ? RightColumn.Width.Value : 0;
        var available = Math.Max(320, Workspace.Bounds.Width - 360 - 8);
        if (left + right <= available) return;
        if (left > 0 && right > 0)
        {
            var fittedLeft = Math.Clamp(available * left / (left + right), 160, available - 160);
            LeftColumn.Width = new GridLength(fittedLeft);
            RightColumn.Width = new GridLength(available - fittedLeft);
        }
        else if (left > 0) LeftColumn.Width = new GridLength(available);
        else if (right > 0) RightColumn.Width = new GridLength(available);
    }

    private void OnRegistryChanged(object? sender, PropertyChangedEventArgs e)
    {
        var registry = SidePanelRegistry.Instance;
        switch (e.PropertyName)
        {
            case nameof(SidePanelRegistry.ActiveLeftPanel):
                ShowLeftPanel(registry.ActiveLeftPanel?.Id);
                break;
            case nameof(SidePanelRegistry.ActiveRightPanel):
                ShowRightPanel(registry.ActiveRightPanel?.Id);
                break;
            case nameof(SidePanelRegistry.LeftSlotVisible):
            case nameof(SidePanelRegistry.RightSlotVisible):
                UpdateSlotVisibility();
                break;
        }
    }

    private void OnPanelServiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PanelService.ZenMode)) UpdateSlotVisibility();
    }

    private void UpdateSlotVisibility()
    {
        var registry = SidePanelRegistry.Instance;
        SetSlot(LeftColumn, LeftPanelHost, LeftSplitter, registry.LeftSlotVisible, PanelService.Instance.SidebarWidth);
        SetSlot(RightColumn, RightPanelHost, RightSplitter, registry.RightSlotVisible, PanelService.Instance.InspectorWidth);
        FitSidePanels();
    }

    private static void SetSlot(ColumnDefinition column, Control host, Control splitter, bool visible, double width)
    {
        host.IsVisible = visible;
        splitter.IsVisible = visible;
        column.Width = visible ? new GridLength(Math.Max(160, width)) : new GridLength(0);
    }

    /// <summary>Remembers the current panel widths so they survive hiding and restarts.</summary>
    private void CaptureSlotWidths()
    {
        if (LeftPanelHost.IsVisible && LeftColumn.ActualWidth > 0) PanelService.Instance.SidebarWidth = LeftColumn.ActualWidth;
        if (RightPanelHost.IsVisible && RightColumn.ActualWidth > 0) PanelService.Instance.InspectorWidth = RightColumn.ActualWidth;
    }

    private Control GetPanel(string id)
    {
        if (_panelCache.TryGetValue(id, out var cached)) return cached;
        var panel = DesktopContributions.Instance.CreatePanel(id, _vm)
                    ?? new TextBlock { Text = Loc.T("This panel is not available."), Margin = new global::Avalonia.Thickness(12) };
        _panelCache[id] = panel;
        return panel;
    }

    private void ShowLeftPanel(string? id)
    {
        CaptureSlotWidths();
        if (id == null) return;
        LeftPanelTitle.Text = SidePanelRegistry.Instance.ActiveLeftPanel?.Title.ToUpperInvariant() ?? string.Empty;
        DesktopContributions.Instance.PanelShown(id, _vm);
        LeftPanelContent.Content = GetPanel(id);
        FillActions(LeftPanelActions, DesktopContributions.Instance.PanelActions(id, _vm));
    }

    private void ShowRightPanel(string? id)
    {
        CaptureSlotWidths();
        if (id == null) return;
        RightPanelTitle.Text = SidePanelRegistry.Instance.ActiveRightPanel?.Title.ToUpperInvariant() ?? string.Empty;
        DesktopContributions.Instance.PanelShown(id, _vm);
        RightPanelContent.Content = GetPanel(id);
        FillActions(RightPanelActions, DesktopContributions.Instance.PanelActions(id, _vm));
    }

    private static void FillActions(StackPanel host, IReadOnlyList<PanelActionItem> actions)
    {
        host.Children.Clear();
        foreach (var action in actions)
        {
            var button = new Button { Classes = { "icon", "small" }, Command = action.Command, Content = new FASymbolIcon { Symbol = action.Icon } };
            ToolTip.SetTip(button, Loc.T(action.ToolTip));
            global::Avalonia.Automation.AutomationProperties.SetName(button, Loc.T(action.ToolTip));
            host.Children.Add(button);
        }
    }

    /// <summary>
    /// Brings an open dialog window forward with this one, so activating the window (Dock, Cmd+Tab, Stage Manager, a
    /// click) never leaves its dialog hidden behind it. A message box drawn inside this window is already in front.
    /// </summary>
    private void OnActivated(object? sender, EventArgs e)
    {
        if (_dialogs.Top is IWindowDialogHandle { Window: { } top } && !ReferenceEquals(top, this)) _dialogs.BringTopForward();
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed) return;
        var restart = UpdateInstaller.RestartProject;
        UpdateInstaller.RestartProject = null;

        // A dialog that is still open must be answered first: bring it forward and stay open. "Quit now" skips this.
        if (WindowDialogs.RaiseIfBlocked(this))
        {
            e.Cancel = true;
            return;
        }

        // Ask about unsaved changes first; closing resumes once the prompt resolves.
        e.Cancel = true;
        if (!await _vm.RequestCloseAsync() || _closeConfirmed) return;

        try
        {
            CaptureSlotWidths();
            PanelService.Instance.SaveLayout();
        }
        catch (Exception ex)
        {
            // A layout that could not be saved must not keep the window open.
            AppLogging.Error("Toucan.Close", "Saving the window layout failed", ex);
        }
        UpdateInstaller.RestartProject = restart;
        _closeConfirmed = true;
        Close();
    }

    /// <summary>
    /// "Quit now": closes without the checks that failed. If the app is still running shortly after (a stuck dialog or a
    /// handler that keeps failing), the watchdog ends the process; the recovery draft is already written.
    /// </summary>
    private void OnQuitNowRequested(object? sender, EventArgs e) => QuitNow();

    private void QuitNow()
    {
        _closeConfirmed = true;
        ForceQuitWatchdog.Start();
        try
        {
            Close();
        }
        catch (Exception ex)
        {
            AppLogging.Error("Toucan.Close", "Closing the window failed while quitting", ex);
            ForceQuitWatchdog.ExitNow();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _vm.QuitNowRequested -= OnQuitNowRequested;
        Activated -= OnActivated;
        SidePanelRegistry.Instance.PropertyChanged -= OnRegistryChanged;
        PanelService.Instance.PropertyChanged -= OnPanelServiceChanged;
        StatusBarService.Instance.Unregister();
        _vm.Dispose();
        base.OnClosed(e);
    }
}
