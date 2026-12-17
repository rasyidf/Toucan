---
title: "error-logging-feedback: tasks"
status: done
archived: 2026-12-12
reason: "Shipped in 1.0.0-rc.1"
updated: 2026-12-11
summary: "All three phases shipped in 1.0.0-rc.1: log files, crash capture, handled-failure logging and Send Feedback."
---
# Tasks

## Phase 1
- [x] Rolling file sink, file logger provider, level parsing, crash marker (Core) with tests
- [x] Desktop: sink at startup, AppDomain/dispatcher/task hooks, Avalonia log sink, remove old error log
- [x] Desktop: Detailed logging toggle and Logs folder row in Settings
- [x] CLI: stderr console logging and `--verbose`
- [x] ProjectService: real loggers for the services it creates

## Phase 3
- [x] Feedback report and GitHub link builder (Core) with tests
- [x] Feedback dialog, Help → Send Feedback, report from the error message and after a crash
- [x] Issue forms replace the Markdown templates
- [x] id-ID strings

## Crash duplicates
- [x] Crash signature in the title and the issue form
- [x] Known-issue search on GitHub, shown in the dialog
- [x] Reported and dismissed crashes are not asked about again in the same version
- [x] Closing after an error while closing the project

## Long-running sessions
- [x] Folder size limit setting (20 MB default), oldest files deleted first
- [x] Entries over 64 KB cut; repeats within a minute counted
- [x] Feedback log tail across files; tests for a month of use with a fake clock

## Phase 2
- [x] `docs/logging.md`: levels, event-id ranges, `[LoggerMessage]`, what never to log
- [x] `IErrorReporter` (log at Warning, then show or return the text); retrofit the desktop catch blocks
- [x] Log or justify each silent catch; replace `Trace.*` calls; log desktop plugin load failures at Error

## Updates
- [x] `Fallbacks` and `CorruptFile`; settings, accounts, memory, sync state and plugin settings record their fallbacks
- [x] `VersionHistory`, the full version string, logged update checks, the release feed
- [x] Upgrade and fallback notices, Help → Release Notes, updates section in the feedback report
- [x] Fixed-in-newer-release lookup before the report offer; changelog convention in `docs/logging.md`
