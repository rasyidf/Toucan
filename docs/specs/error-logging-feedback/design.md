---
title: "error-logging-feedback: design"
status: done
archived: 2026-12-12
reason: "Shipped in 1.0.0-rc.1"
updated: 2026-12-11
summary: "Rolling file sink + ILoggerProvider in Core, crash marker, feedback report builder and GitHub issue link."
---
# Design: error logging and feedback

## Toucan.Core/Logging

| Type | Role |
| --- | --- |
| `LogFolder` | `<UserData>/Toucan/logs`, the crash marker path, listing log files by day and roll, and reading the last lines across the newest files. |
| `RollingFileSink` | Thread-safe writer: one file per day, roll at a size limit (a quarter of the folder limit at most), prune by age and by folder size (oldest first, never the open file), cut entries over 64 KB, count repeats within a minute instead of writing them, never throws. Takes a `Func<string,string>` redactor that the host can replace once DI is built. |
| `FileLoggerProvider` | `ILoggerProvider` over a sink. Formats `2026-12-11T09:00:00.000+07:00 WARN  [Category] message`, exception on the following lines. |
| `ToucanLogLevels` | Parses `TOUCAN_LOG_LEVEL`. |
| `CrashMarker` | Writes, reads and deletes `last-crash.txt` (redacted, capped at 64 KB). |

Redaction happens in the sink, so every provider path (host categories, plugin categories, crash handler before DI)
is covered by one call. Before DI exists the sink redacts with a fresh `DiagnosticsService`; after DI the app points
it at the container's instance, so secrets registered at run time are masked too.

## Toucan.Core/Feedback

| Type | Role |
| --- | --- |
| `FeedbackKind` | `Bug`, `Idea`. |
| `FeedbackReport` | Summary, details, kind, optional diagnostics text. |
| `FeedbackLink` | Builds the issue URL: `template=bug_report.yml` or `feature_request.yml`, `title`, and field ids (`what-happened`, `diagnostics`, or `problem`). Drops diagnostics past the 8,000-character limit and reports that it did. |
| `FeedbackReport.ToMarkdown()` | The full report for the clipboard. |
| `CrashSignature` | `Compute(text or exception)` → `crash-xxxxxx`: SHA-256 of the type and three normalized frames. |
| `KnownIssueLookup` | GitHub issue search for a signature; picks the oldest open match, else the newest closed one. Never throws. |
| `ReportedCrashStore` | `reported-crashes.json` next to the settings: signature, version, reported or dismissed (200 kept). |

## Desktop

- `Program.Main` creates the sink (`AppLogging.Start`) and hooks `AppDomain.UnhandledException` before Avalonia starts,
  so a crash during startup is still recorded. `LogToTrace` is replaced by `AvaloniaLogSink`.
- `App.ConfigureServices(..., logSink)` adds the file provider only when the app passes a sink; tests pass none.
- `FeedbackViewModel` + `FeedbackDialog`; `IDialogService.ShowFeedbackAsync(FeedbackViewModel)`.
- `IErrorReporter` / `ErrorReporter` (Services): `ShowAsync(ex, title, summary)` logs at Warning (event 1000) and shows
  a message; `Note(ex, summary)` logs and returns the text for a status line. The category comes from the caller's file
  (`[CallerFilePath]`, partial-file suffix removed). The container registers one over the message service and logger
  factory and `MainWindowServices.Errors` passes it in; `ErrorReporter.LogOnly` serves views and item view models
  made outside the container and logs through `AppLogging`.
- Updates: `Toucan.Core/Updates` holds `ReleaseVersion` and `VersionHistory`; `Toucan.Core/Logging/Fallbacks` and
  `Toucan.Core/Services/CorruptFile` record what Toucan fell back from. `ReleaseFeed` (Services) reads the GitHub
  releases once per 30 minutes and is shared by the update check and `UpdateService.FindFix`. `App.RecordVersion`
  runs at start; `MainWindowViewModel.ShowStartupNotices` shows the update and fallback notices once the window opens.
- `MainWindowViewModel.SendFeedbackCommand` replaces the plain link; `ReportIssueCommand` stays as an alias so
  the Start screen binding keeps working.

## CLI

`AddLogging(b => b.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace).SetMinimumLevel(level))`, with
`-v`/`--verbose` stripped from the arguments before command parsing.
