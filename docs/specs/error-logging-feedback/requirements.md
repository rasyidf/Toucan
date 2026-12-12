---
title: "error-logging-feedback: requirements"
status: done
archived: 2026-12-12
reason: "Shipped in 1.0.0-rc.1"
progress: "phases 1, 2 and 3"
updated: 2026-12-11
summary: "One redacted logging pipeline for the desktop app and CLI, crash capture, and an in-app feedback form that opens a pre-filled GitHub issue."
---
# Requirements: error logging and feedback

## Context

Before this work the desktop app logged to a console nobody sees (`WinExe`, macOS bundle), the CLI registered logging
with no provider, unhandled exceptions went to an unbounded, unredacted `toucan-avalonia-errors.log`, background-thread
crashes were not recorded, and Help → Report an Issue only opened the issues page.

## Decisions

| Topic | Decision |
| --- | --- |
| File log | A small rolling file sink in Toucan.Core; no new packages. |
| Redaction | Every line goes through `IDiagnosticsService.Redact` before it is written. |
| Feedback delivery | A pre-filled GitHub issue (issue form fields from the URL). No backend, no telemetry. |
| Crash reporting | Local only. After a crash, the next launch offers to report it. Nothing is sent automatically. |
| Duplicate crashes | A crash signature in the issue title; the app searches GitHub for it (only the signature is sent) and offers the existing issue. A crash already reported or dismissed in this version is not asked about again. No server-side dedupe. |
| Scope | Phase 1 (pipeline), phase 3 (feedback) and phase 2 (conventions in `docs/logging.md`, `IErrorReporter`, every desktop catch logs or says why not). Expected failures are logged and shown without *Report…*; only unexpected ones offer it. |

## Phase 1: one logging pipeline

1. The desktop app writes a log file under `<UserData>/Toucan/logs/` named `toucan-YYYYMMDD.log`; a file rolls over
   at 5 MB, or a quarter of the folder limit if that is smaller (`toucan-YYYYMMDD.1.log`, …). Files older than 7 days
   are deleted, and the oldest files go first once the folder passes its limit (Settings → Integration → *Log folder
   limit*, 20 MB by default, 5–1000 MB). The file being written is never deleted.
   An entry longer than 64 KB is cut with a note of how much was left out, and an entry repeated within a minute is
   written once, followed by "(repeated N more times since HH:mm:ss)".
2. Every line is redacted (secrets registered with the diagnostics service, bearer tokens, `key=value` credentials,
   URL passwords, long tokens, the home folder).
3. The default level is Information for the file and Warning for the console. `TOUCAN_LOG_LEVEL`
   (`trace`, `debug`, `information`, `warning`, `error`, `critical`, `none`) overrides both, and Settings →
   Integration → Developer → *Detailed logging* lowers the file level to Debug.
4. Unhandled exceptions from the UI thread, unobserved tasks and `AppDomain.UnhandledException` are logged at
   Critical through `ILogger`. A terminating crash also writes `logs/last-crash.txt`. `toucan-avalonia-errors.log`
   is no longer written.
5. Avalonia's own log (`LogToTrace`) goes to the same pipeline at Warning and above.
6. The CLI logs to stderr at Warning; `-v`/`--verbose` lowers it to Debug. Normal output stays on stdout.
7. Services that `ProjectService` creates itself get real loggers when a logger factory is available.
8. Settings → Integration → Folders lists the logs folder with an Open button.
9. Tests never write to the user's log folder.
10. Feedback diagnostics take the last 100 log lines across the newest files, so a fresh roll still shows context.

## Phase 3: feedback

1. Help → *Send Feedback…* (and the Start screen's report entry) opens a feedback dialog with: kind (bug, idea),
   a one-line summary, details/steps, and *Include diagnostics* (on by default for bugs).
2. The dialog shows a preview of exactly the diagnostics that would be included: app version, OS, runtime,
   plugins and their state, and the last 100 lines of the current log, all redacted.
3. *Open on GitHub* opens `https://github.com/rasyidf/Toucan/issues/new` with the matching issue form and its fields
   filled in. When the URL would exceed 8,000 characters, the diagnostics are left out of the URL, copied to the
   clipboard, and the diagnostics field says to paste them.
4. *Copy* copies the full report as Markdown; *Open log folder* reveals the logs.
5. After a crash, the next launch asks "Toucan closed unexpectedly. Report it?". Yes opens the feedback dialog
   with the crash attached; either answer deletes the marker.
6. The unexpected-error message on the UI thread offers *Report…*, which opens the dialog with that exception.
7. `.github/ISSUE_TEMPLATE/bug_report.md` and `feature_request.md` become issue forms (`*.yml`) whose field ids match
   the dialog.
8. All new UI text has an id-ID translation.

## Crash duplicates

9. A crash or unexpected error gets a signature, `crash-` and six hex digits, from the exception type and its top
   three frames (Toucan's own frames first) without the message, paths, line numbers or compiler-generated names.
   The same bug gives the same signature across runs, machines and messages.
10. The signature leads the issue title (`[crash-3f9a2b] …`) and fills the bug form's `signature` field.
11. While the dialog is open, the app asks GitHub's issue search for the signature; only the signature is sent, and
    any failure counts as "not found". A match shows a bar with the issue and *Open issue*, which copies the report
    as Markdown to paste as a comment. A closed match says it may be fixed in a newer version.
12. Opening a new or existing issue, or copying the report, marks the signature as reported for this app version;
    *Not now* or *Close* marks it dismissed. Either way the next-launch prompt stays quiet for that crash in this
    version, and the error message is shown without *Report…*. A newer version asks again.
13. An error while closing the window never keeps the app open: it is logged and the user can quit anyway.

## Phase 2: handled failures

14. Every desktop `catch` logs the failure, rethrows it, handles cancellation, or says in a comment why it is ignored
    (a file gone between listing and reading, a culture code that is not a culture, input still being typed).
15. Commands catch only the exceptions they expect and report them through `IErrorReporter`: logged at Warning with
    event id 1000, the calling type as the category and the method name, then shown as before. The text the user
    sees does not change. Anything else reaches the global handler and offers *Report…*.
16. A desktop plugin part that fails to load is logged at Error under `Plugin.<id>`.
17. No code writes to `Trace`, `Debug` or `Console` for diagnostics. The conventions are in `docs/logging.md`.

## Updates

18. Toucan records each version that runs (`version-history.json`, the last 20) and logs an upgrade, a downgrade or a
    first run at start. The log, diagnostics and feedback report use the full version string, labels included.
19. Every update check is logged with its channel, the current version and its result or failure.
20. A file Toucan cannot use and falls back from is logged at Warning (`Toucan.Fallback`, event 1001) and listed in
    one notice per start, naming the copy it set aside; after an update, the notice names the previous version.
21. After an upgrade, a notice offers the release notes. Help → Release Notes opens them at any time.
22. Before offering to report a crash or an error, Toucan searches the notes of newer releases on its channel for the
    crash signature or issue number. If one fixes it, Toucan offers that release first; *Report…* stays. The
    lookup waits at most 3 seconds and never blocks the report.
