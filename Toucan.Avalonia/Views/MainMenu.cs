using System.Collections.Specialized;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using Toucan.Avalonia.Locales;
using Toucan.Avalonia.Services;
using Toucan.Avalonia.ViewModels;
using Toucan.Avalonia.Views.Components;
using Toucan.Core.Commands;
using Toucan.Plugins;

namespace Toucan.Avalonia.Views;

/// <summary>
/// Builds the application menu from one definition: a native global menu bar on macOS,
/// and an in-window <see cref="Menu"/> on Windows and Linux.
/// </summary>
internal static class MainMenu
{
    private sealed record Item(
        string Header,
        ICommand? Command = null,
        object? Parameter = null,
        string? Action = null,
        IReadOnlyList<Item>? Children = null,
        bool IsSeparator = false,
        bool RequiresProject = false);

    private const string ExtensionsHeader = "E_xtensions";

    private static readonly Item Separator = new("-", IsSeparator: true);

    /// <summary>
    /// Every runnable menu item as a flat list for the command palette: the category is the top-level menu,
    /// nested items read "Parent › Child", and the shortcut comes from the same table as the menu labels.
    /// </summary>
    public static IReadOnlyList<PaletteCommand> PaletteCommands(Window window, MainWindowViewModel vm)
    {
        var result = new List<PaletteCommand>();
        foreach (var top in Build(window, vm))
        {
            // Plugin commands are added below under their own category, not as "Extensions › Category › Title".
            if (top.Header == ExtensionsHeader) continue;
            var category = Loc.T(top.Header).Replace("_", string.Empty, StringComparison.Ordinal);
            Flatten(top.Children ?? [], category, string.Empty, result);
        }
        AddPluginPaletteCommands(result, vm.HasProject);
        return result;
    }

    private static IEnumerable<RegisteredCommand> PluginCommands(CommandPlacement placement, bool hasProject) =>
        KeybindingService.Registry.Commands
            .Where(c => c.PluginId is not null && c.Definition.Placements.HasFlag(placement)
                && (hasProject || !c.Definition.RequiresWorkspace) && KeybindingService.Registry.GetState(c.Id).IsVisible);

    private static void AddPluginPaletteCommands(List<PaletteCommand> into, bool hasProject)
    {
        var registry = KeybindingService.Registry;
        foreach (var command in PluginCommands(CommandPlacement.CommandPalette, hasProject))
        {
            var shortcut = KeybindingService.ToGesture(registry.GetShortcut(command.Id))?.ToString("p", null);
            into.Add(new PaletteCommand(registry.GetCategory(command.Id), registry.GetTitle(command.Id), shortcut, RegistryCommand.For(registry, command.Id)));
        }
    }

    /// <summary>Plugin commands that asked for a menu, one submenu per category under Extensions.</summary>
    private static Item? ExtensionsMenu(bool hasProject)
    {
        var registry = KeybindingService.Registry;
        var groups = PluginCommands(CommandPlacement.Menu, hasProject)
            .GroupBy(c => registry.GetCategory(c.Id))
            .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new Item(g.Key, Children: g
                .OrderBy(c => registry.GetTitle(c.Id), StringComparer.CurrentCultureIgnoreCase)
                .Select(c => new Item(registry.GetTitle(c.Id), RegistryCommand.For(registry, c.Id), Action: c.Id))
                .ToList()))
            .ToList();
        return groups.Count == 0 ? null : new Item(ExtensionsHeader, Children: groups);
    }

    private static void Flatten(IEnumerable<Item> items, string category, string prefix, List<PaletteCommand> into)
    {
        foreach (var item in items)
        {
            if (item.IsSeparator) continue;
            // Recent projects are menu items labelled with their full path; the palette only needs the folder name.
            var header = item.Parameter is string path && item.Header == path ? Path.GetFileName(path.TrimEnd('/', '\\')) : Loc.T(item.Header);
            var title = prefix + header;
            if (item.Children != null) { Flatten(item.Children, category, title + " › ", into); continue; }
            if (item.Command == null) continue;
            var gesture = GestureOf(item.Action);
            into.Add(new PaletteCommand(category, title, gesture?.ToString("p", null), item.Command, item.Parameter));
        }
    }

    private static readonly HashSet<KeyGesture> s_nativeGestures = [];

    /// <summary>Gestures owned by the native menu (macOS only); the window must not bind them again.</summary>
    public static IReadOnlySet<KeyGesture> NativeGestures => s_nativeGestures;

    public static void Attach(Window window, MainWindowViewModel vm, ContentControl host)
    {
        void Rebuild()
        {
            var items = Build(window, vm);
            if (PlatformService.IsMacOS)
            {
                // Exit and About work with a dialog open; every other item brings the open dialog forward instead.
                ICommand? Guard(ICommand? command) =>
                    command is null || ReferenceEquals(command, vm.ExitCommand) || ReferenceEquals(command, vm.HelpAboutCommand)
                        ? command
                        : new DialogGuardCommand(window, command);
                // macOS can't swap the root menu after it's exported; refill the existing one instead.
                s_nativeGestures.Clear();
                // Cmd+, is owned by the application menu declared in App.axaml.
                s_nativeGestures.Add(new KeyGesture(Key.OemComma, KeyModifiers.Meta));
                var root = NativeMenu.GetMenu(window);
                if (root == null)
                {
                    root = new NativeMenu();
                    FillNative(root, items, Guard);
                    NativeMenu.SetMenu(window, root);
                }
                else
                {
                    root.Items.Clear();
                    FillNative(root, items, Guard);
                }
                host.IsVisible = false;
                // Opening or closing a project changes which shortcuts the native menu owns.
                KeybindingService.Refresh(window, s_nativeGestures);
            }
            else
            {
                var menuItems = items.Select(ToMenuItem).OfType<MenuItem>().ToList();
                if (host.Content is ResponsiveMenu menu) menu.SetItems(menuItems);
                else
                {
                    var created = new ResponsiveMenu();
                    created.SetItems(menuItems);
                    host.Content = created;
                }
            }
        }

        Rebuild();
        // Plugin commands appear and disappear with the project; shortcut changes show in the menu labels.
        var registry = KeybindingService.Registry;
        var rebuildQueued = 0;
        void RebuildOnUi()
        {
            // Rebinding the built-ins raises many change events at once; one rebuild covers them all.
            if (Interlocked.Exchange(ref rebuildQueued, 1) == 1) return;
            global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                Interlocked.Exchange(ref rebuildQueued, 0);
                Rebuild();
            });
        }
        void OnCommandsChanged(object? sender, EventArgs e) => RebuildOnUi();
        void OnShortcutsChanged(object? sender, ShortcutChangedEventArgs e) => RebuildOnUi();
        registry.CommandsChanged += OnCommandsChanged;
        registry.ShortcutsChanged += OnShortcutsChanged;
        window.Closed += (_, _) =>
        {
            registry.CommandsChanged -= OnCommandsChanged;
            registry.ShortcutsChanged -= OnShortcutsChanged;
        };
        // The Open Recent submenu lists projects, so rebuild when the list changes.
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainWindowViewModel.RecentProjects) or nameof(MainWindowViewModel.CopyTemplates) or nameof(MainWindowViewModel.ProjectSettings) or nameof(MainWindowViewModel.HasProject))
                Rebuild();
        };
    }

    private static List<Item> Build(Window window, MainWindowViewModel vm)
    {
        var mac = PlatformService.IsMacOS;
        var recent = vm.RecentProjects.Select(p => new Item(p.Path, vm.OpenRecentProjectCommand, p.Path)).ToList();
        if (recent.Count > 0)
        {
            recent.Add(Separator);
            recent.Add(new Item("Clear Recent", vm.ClearRecentProjectsCommand));
        }
        else
        {
            recent.Add(new Item("No recent projects"));
        }

        var templates = vm.CopyTemplates.Select((t, i) => new Item($"{i + 1}. {t}", vm.CopyAsTemplateCommand, i, i < 5 ? $"Copy Template {i + 1}" : null)).ToList();

        var file = new List<Item>
        {
            new("New Project…", vm.NewFolderCommand, Action: "New Project"),
            new("Open Folder…", vm.OpenFolderCommand, Action: "Open Folder"),
            new("Open Project File…", vm.OpenProjectFileCommand),
            new("Import Existing Project…", vm.ImportProjectCommand),
            new("Open Recent", Children: recent),
            Separator,
            new("Save", vm.SaveCommand, Action: "Save", RequiresProject: true),
            new("Save As…", vm.SaveToCommand, Action: "Save As", RequiresProject: true),
            Separator,
            new("Import Translations…", vm.ImportCommand, RequiresProject: true),
            new("Import from Excel…", vm.ImportExcelCommand, RequiresProject: true),
            new("Export…", vm.ExportCommand, RequiresProject: true),
            new("Export to Excel…", vm.ExportExcelCommand, RequiresProject: true),
            Separator,
            new($"Reveal in {PlatformService.FileManagerName}", vm.RevealInFileManagerCommand, RequiresProject: true),
            new("Reload from Disk", vm.RefreshCommand, Action: "Refresh", RequiresProject: true),
            new("Close Project", vm.CloseProjectCommand, Action: "Close Project", RequiresProject: true),
        };
        if (!mac)
        {
            file.Add(Separator);
            file.Add(new Item("Exit", vm.ExitCommand));
        }

        var edit = new List<Item>
        {
            new("Undo", SmartTextCommand(window, vm.UndoCommand, t => t.Undo()), Action: "Undo"),
            new("Redo", SmartTextCommand(window, vm.RedoCommand, t => t.Redo()), Action: "Redo"),
            Separator,
        };
        if (mac)
        {
            // The native menu owns Cmd+X/C/V/A on macOS, so route them to the focused text box.
            edit.Add(new Item("Cut", SmartTextCommand(window, null, t => t.Cut()), Action: "__cut"));
            edit.Add(new Item("Copy", SmartTextCommand(window, null, t => t.Copy()), Action: "__copy"));
            edit.Add(new Item("Paste", SmartTextCommand(window, null, t => t.Paste()), Action: "__paste"));
            edit.Add(new Item("Select All", SmartTextCommand(window, null, t => t.SelectAll()), Action: "__selectall"));
            edit.Add(Separator);
        }
        edit.AddRange(new Item[]
        {
            new("Cut Key Values", vm.EditCutCommand),
            new("Copy Key Values", vm.EditCopyCommand),
            new("Paste Key Values", vm.EditPasteCommand),
            new("Copy Key As", Children: templates),
            Separator,
            new("Add Translation Key…", vm.NewItemCommand, Action: "Add Translation Key"),
            new("Rename Key…", vm.RenameItemCommand, Action: "Rename"),
            new("Duplicate Key", vm.DuplicateItemCommand, Action: "Duplicate"),
            new("Delete Key…", vm.DeleteItemCommand, Action: "Delete"),
            new("Hide Namespace", vm.HideNamespaceCommand),
            Separator,
            new("Add Language…", vm.NewLanguageCommand, Action: "Add Language"),
            new("Manage Languages…", vm.ManageLanguagesCommand),
            Separator,
            new("Compare with Folder…", vm.CompareWithFolderCommand),
            new("Sync from Compared…", vm.SyncFromCompareCommand),
            new("Stop Comparing", vm.CloseCompareCommand),
            Separator,
            new("Transform Values", Children:
            [
                new("lowercase", vm.ConvertLowercaseCommand),
                new("UPPERCASE", vm.ConvertUppercaseCommand),
                new("Sentence case", vm.ConvertSentenceCaseCommand),
                new("Title Case", vm.ConvertTitleCaseCommand),
                Separator,
                new("Trim Whitespace", vm.TrimWhitespaceCommand),
                new("Trim Line by Line", vm.TrimLineByLineCommand),
                new("Simplify Whitespace", vm.SimplifyWhitespaceCommand),
            ]),
            new("Generate Plural Forms", vm.GeneratePluralFormsCommand),
            new("Generate Gender Forms", vm.GenerateGenderFormsCommand),
            Separator,
            new("Add Missing Entries", vm.AddMissingTranslationsCommand),
            new("Delete Empty Keys…", vm.DeleteUnusedTranslationsCommand),
        }.Select(item => item with { RequiresProject = true }));

        var find = new List<Item>
        {
            new("Filter Keys", vm.FocusSearchCommand, Action: "Find"),
            new("Search & Replace", vm.OpenSearchPanelCommand, Action: "Search & Replace"),
            Separator,
            new("Show Untranslated", vm.ShowUntranslatedCommand),
            new("Show Needs Review", vm.ShowNeedsReviewCommand),
            new("Show Not Approved", vm.ShowNotApprovedCommand),
            new("Show Approved", vm.ShowApprovedCommand),
            new("Show Translated", vm.ShowTranslatedCommand),
            new("Show Machine Translated", vm.ShowMachineTranslatedCommand),
            new("Show Changed This Session", vm.ShowChangedThisSessionCommand),
            Separator,
            new("Clear Filter", vm.ClearFilterCommand, Action: "Clear Filter"),
        };

        var view = new List<Item>
        {
            new("Toggle Tree / List", vm.ToggleViewModeCommand, RequiresProject: true),
            new("Toggle Left Panel", PanelService.Instance.ToggleSidebarCommand, Action: "Toggle Left Panel", RequiresProject: true),
            new("Toggle Right Panel", PanelService.Instance.ToggleInspectorCommand, Action: "Toggle Right Panel", RequiresProject: true),
            new("Toggle Status Bar", PanelService.Instance.ToggleStatusBarCommand),
            new("Command Palette…", vm.ToggleCommandPaletteCommand, Action: "Command Palette"),
            Separator,
            new("Editor Mode", vm.SwitchToEditorModeCommand, Action: "Editor Mode", RequiresProject: true),
            new("Review Mode", vm.SwitchToReviewModeCommand, Action: "Review Mode", RequiresProject: true),
            new("Audit Mode", vm.SwitchToAuditModeCommand, Action: "Audit Mode", RequiresProject: true),
            new("Next Stage", vm.CycleEditorModeCommand, Action: "Next Stage", RequiresProject: true),
            new("Workflow", Children:
            [
                new("Direct Editing", vm.UseDirectWorkflowCommand, Action: "Direct Editing Workflow", RequiresProject: true),
                new("Pipelined (Edit › Review › Audit)", vm.UsePipelinedWorkflowCommand, Action: "Pipelined Workflow", RequiresProject: true),
            ]),
            Separator,
            new("Focused Editor", vm.ToggleFocusedEditorCommand, Action: "Focused Editor", RequiresProject: true),
            new("Zen Mode", vm.ToggleZenModeCommand, Action: "Zen Mode", RequiresProject: true),
            new("Multi-select", vm.ToggleMultiSelectCommand, RequiresProject: true),
            new("Show All Items (No Paging)", vm.ToggleInfiniteScrollCommand, RequiresProject: true),
            new("Full Screen", vm.ToggleFullscreenCommand, Action: "Fullscreen"),
        };

        var translate = new List<Item>
        {
            new("Pre-translate…", vm.PreTranslateBulkCommand, Action: "Pre-translate", RequiresProject: true),
            new("Translate Selected Key", vm.TranslateSelectedKeyCommand, RequiresProject: true),
            new("Fill Empty Values in View", vm.PreTranslateVisibleCommand, RequiresProject: true),
            new("Approve All in View", vm.ApproveVisibleCommand, RequiresProject: true),
            Separator,
            new("Run Validation", vm.RunValidationCommand, Action: "Run Validation", RequiresProject: true),
            new("AI", Children:
            [
                new("Analyze Translations…", vm.AnalyzeTranslationsCommand, RequiresProject: true),
                new("Check Source Clarity…", vm.CheckSourceClarityCommand, RequiresProject: true),
                Separator,
                new("AI Settings…", vm.OpenAiSettingsCommand),
            ]),
            new("Statistics…", vm.GenerateStatisticsBulkCommand, RequiresProject: true),
            Separator,
            new("Scan Source Code", vm.ScanSourceCodeCommand, RequiresProject: true),
            new("Translation Memory", Children:
            [
                new("Learn from This Project", vm.LearnProjectIntoMemoryCommand, RequiresProject: true),
                new("Import TMX…", vm.ImportTmxCommand),
                new("Export TMX…", vm.ExportTmxCommand),
                Separator,
                new("Clear…", vm.ClearTmCommand),
            ]),
            Separator,
            new("Translation Providers…", new RelayCommand(() => _ = App.Dialogs.ShowProviderSettingsAsync(vm.HasProject ? vm.CurrentPath : null))),
        };

        var sources = new List<Item>
        {
            new("Open from a Service…", vm.OpenFromServiceCommand, Action: "Open From Service"),
            new("Pull…", vm.PullSourceCommand, Action: "Pull", RequiresProject: true),
            new("Push…", vm.PushSourceCommand, Action: "Push", RequiresProject: true),
            new("Sync…", vm.SyncSourceCommand, Action: "Sync", RequiresProject: true),
            new("Show Conflicts", vm.ShowSourceConflictsCommand, Action: "Show Conflicts", RequiresProject: true),
            Separator,
            new("Add Connection…", vm.AddSourceConnectionCommand, Action: "Add Connection", RequiresProject: true),
            new("Accounts…", vm.ShowSourceAccountsCommand, Action: "Accounts"),
        };

        var settings = new List<Item>
        {
            new("Project Properties…", vm.ShowProjectPropertiesCommand, RequiresProject: true),
            new("Plugins…", vm.ShowPluginsCommand),
        };
        if (!mac)
        {
            settings.Insert(0, new Item("Preferences…", vm.ShowPreferencesCommand, Action: "Preferences"));
        }

        var help = new List<Item>
        {
            new("Keyboard Shortcuts", vm.ToggleShortcutSheetCommand, Action: "Keyboard Shortcuts"),
            new("Documentation", vm.HelpHomepageCommand),
            new("Send Feedback…", vm.SendFeedbackCommand),
            new("Copy Diagnostics", vm.CopyDiagnosticsCommand),
            new("Migration report…", vm.ShowMigrationReportCommand, RequiresProject: true),
        };
        if (!mac) help.Add(new Item("About Toucan", vm.HelpAboutCommand));

        var menus = new List<Item>
        {
            new("_File", Children: file),
            new("_Edit", Children: edit, RequiresProject: !mac),
            new("F_ind", Children: find, RequiresProject: true),
            new("_View", Children: view),
            new("_Translate", Children: translate),
        };
        if (vm.HasSources) menus.Add(new("S_ources", Children: sources));
        if (ExtensionsMenu(vm.HasProject) is { } extensions) menus.Add(extensions);
        menus.Add(new(mac ? "Project" : "_Settings", Children: settings));
        menus.Add(new("_Help", Children: help));
        return VisibleItems(menus, vm.HasProject);
    }

    /// <summary>One visibility policy for native menus, the responsive bar and the palette.</summary>
    private static List<Item> VisibleItems(IEnumerable<Item> items, bool hasProject)
    {
        var visible = new List<Item>();
        foreach (var item in items)
        {
            if (item.RequiresProject && !hasProject) continue;
            var current = item;
            if (item.Children != null)
            {
                var children = VisibleItems(item.Children, hasProject);
                if (children.Count == 0) continue;
                current = item with { Children = children };
            }
            if (current.IsSeparator && (visible.Count == 0 || visible[^1].IsSeparator)) continue;
            visible.Add(current);
        }
        if (visible.Count > 0 && visible[^1].IsSeparator) visible.RemoveAt(visible.Count - 1);
        return visible;
    }

    /// <summary>Uses the focused text box when there is one (text undo, clipboard), otherwise the app command.</summary>
    private static RelayCommand SmartTextCommand(Window window, ICommand? fallback, Action<TextBox> textAction) => new(() =>
    {
        if (window.FocusManager?.GetFocusedElement() is TextBox tb) textAction(tb);
        else if (fallback?.CanExecute(null) == true) fallback.Execute(null);
    });

    private static KeyGesture? GestureOf(string? action)
    {
        var primary = PlatformService.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control;
        return action switch
        {
            null => null,
            "__cut" => new KeyGesture(Key.X, primary),
            "__copy" => new KeyGesture(Key.C, primary),
            "__paste" => new KeyGesture(Key.V, primary),
            "__selectall" => new KeyGesture(Key.A, primary),
            _ => KeybindingService.GestureFor(action)
        };
    }

    private static object ToMenuItem(Item item)
    {
        if (item.IsSeparator) return new Separator();
        var mi = new MenuItem
        {
            Header = Loc.T(item.Header),
            Command = item.Command,
            CommandParameter = item.Parameter,
            InputGesture = GestureOf(item.Action),
            IsEnabled = item.Command != null || item.Children != null
        };
        if (item.Children != null) mi.ItemsSource = item.Children.Select(ToMenuItem).ToList();
        return mi;
    }

    private static NativeMenu ToNative(IEnumerable<Item> items, Func<ICommand?, ICommand?> guard)
    {
        var menu = new NativeMenu();
        FillNative(menu, items, guard);
        return menu;
    }

    private static void FillNative(NativeMenu menu, IEnumerable<Item> items, Func<ICommand?, ICommand?> guard)
    {
        foreach (var item in items)
        {
            if (item.IsSeparator)
            {
                menu.Items.Add(new NativeMenuItemSeparator());
                continue;
            }
            var header = Loc.T(item.Header).Replace("_", string.Empty, StringComparison.Ordinal);
            if (item.Children != null)
            {
                menu.Items.Add(new NativeMenuItem(header) { Menu = ToNative(item.Children, guard) });
                continue;
            }
            menu.Items.Add(Native(header, guard(item.Command), item.Action, item.Parameter));
        }
    }

    private static NativeMenuItem Native(string header, ICommand? command, string? action, object? parameter = null)
    {
        var mi = new NativeMenuItem(header)
        {
            Command = command,
            CommandParameter = parameter,
            IsEnabled = command != null
        };

        // Keys that edit text (Delete, Escape, F2) must reach text boxes, so they stay window bindings.
        var gesture = GestureOf(action);
        var isTextKey = action != null && KeybindingService.IsTextEditingKey(action) && action is not ("Undo" or "Redo");
        if (gesture != null && !isTextKey)
        {
            mi.Gesture = gesture;
            s_nativeGestures.Add(gesture);
        }
        return mi;
    }
}
