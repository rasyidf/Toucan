---
title: "multi-window: requirements"
status: planned
progress: "0/9 requirements met"
updated: 2026-12-14
summary: "Several projects open at once, one window each, in one Toucan process: opening a project uses a new window, a project open twice focuses its window, and plugins follow the focused window."
---
# Requirements: multi-window

## Context

Toucan has one window per process. `App.OnFrameworkInitializationCompleted` builds one service provider and one
`MainWindow`, and opening a project (Open, Recent, Finder *Open with*, drag-in) replaces the one that is open. People
who work on two codebases, or check one set of translations against another, start a second copy of the app
(`open -n -a Toucan`). The two copies don't know about each other: they write the same settings, recent list,
translation memory and logs, and the last one to save its settings wins.

Compare (Project → Compare with Folder…) covers reading one project beside another. This spec is about editing several
projects at once.

## Decisions

| Topic | Decision |
| --- | --- |
| Process | One process, several windows. No second app instance. |
| Open target | Opening a project when this window already has one opens a new window. An empty window (Start screen) is reused. File → Open in This Window replaces the current project. |
| Same project twice | Opening a project that is already open focuses its window. One window per project, so two windows never save over each other. |
| Plugins | Plugins see the focused window's workspace. No plugin API change; the 1.0 contract stays as it is. Work a plugin starts belongs to the window it started in and is cancelled when that window's project closes. |
| App-wide state | Settings, accounts, secrets, translation memory, AI settings, prompts, plugins, dictionaries, [language packs](../language-packs/design.md#store-and-versions), recent projects, logs and the version history stay single and shared by every window. |
| Target release | Not decided. The spec is written against `release/v1.0`; the work lands after Compare. |

## Requirements

1. File → New Window opens an empty window (Start screen). It works from the menu, the macOS dock menu and a shortcut
   (Cmd/Ctrl+Shift+N).
2. Open, Open Recent, the Start screen, Finder *Open with*, `Toucan <path>` sent to a running app, and dropping a folder
   on a window open the project in a new window when the current window has a project, and in the current window when it
   has none. File → Open in This Window keeps today's behaviour.
3. Opening a project that is open in another window brings that window forward instead. Paths are compared as full,
   case-normalized paths on case-insensitive file systems.
4. Each window has its own project, workspace, undo history, dirty state, validation, file watcher, auto-save, audit,
   comments, recovery drafts, panels, editor mode, Zen mode, status bar, selection and Compare link.
5. Every dialog and message box belongs to the window that asked for it, and blocks only that window.
6. Closing a window with unsaved changes asks about that window's project only. Quitting asks about each window with
   unsaved changes in turn and can be cancelled at any of them. The app quits when the last window closes (macOS:
   unless *keep running with no windows* is chosen, which is out of scope here).
7. *Open last project on startup* reopens every window that was open at quit, in the same places, and their projects.
8. Plugins: commands, panels and AI and source actions act on the focused window. A plugin's long-running work keeps
   the workspace it started with, even if another window takes focus, and is cancelled when that project closes.
9. Nothing shared is written by two windows at once: settings, the recent list, the translation memory and the panel
   layout save through one owner and every window sees the change.

## Out of scope

- Tabs, or several projects in one window.
- Moving a project from one window to another.
- Take or Sync between two open windows (Compare does this for a folder that is not open for editing).
- A second process on purpose (a shortcut to `open -n`) or IPC between processes.
