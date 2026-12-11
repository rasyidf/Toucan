---
title: Logging and error handling
status: active
updated: 2026-12-11
summary: How Toucan code logs and handles errors - levels, event ids, IErrorReporter for expected failures, what a catch block must do, and what never goes in a log.
---

# Logging and error handling

Toucan writes one log, set up in `AppLogging` (desktop) and `Program` (CLI). See
[the error logging spec](specs/error-logging-feedback/requirements.md) for where the files are, how big they get and
how they are redacted. This page covers the code that writes to that log.

## Getting a logger

| Where | How |
| --- | --- |
| Core services | Take `ILogger<T>` in the constructor (`NullLogger<T>.Instance` when it is optional). |
| Desktop services and view models made by the container | Take `ILogger<T>`, or `IErrorReporter` for failures the user should see. |
| Desktop code made outside the container (views, item view models) | `ErrorReporter.LogOnly` to log a failure that the code shows itself. |
| Before the container exists, crash and close paths | `AppLogging.Error`, `AppLogging.Warn`, `AppLogging.Crash`. |
| Plugins | The `ILogger` the host gives them, with the category `Plugin.<id>`. |

Don't use `Console`, `Debug.WriteLine` or `Trace`. Their output never reaches the log file, so it never reaches a bug
report either.

## Levels

| Level | Use for | Example |
| --- | --- | --- |
| Critical | The app or a command cannot go on. Only the global handlers use it. | Unhandled exception |
| Error | Something failed that should not have, and the app recovered. | Closing the project threw |
| Warning | An expected failure, or something unusual the user may ask about later. | A file could not be read, a provider refused a request |
| Information | Milestones you would want in a bug report: start, project opened, saved, plugin loaded. Not per key or per keystroke. | `Project opened successfully: …` |
| Debug | Detail for investigating a problem. Written only with *Detailed logging* on. | Timings, counts, chosen code paths |
| Trace | Not used. | |

The file keeps Information and above by default. Settings → Integration → *Detailed logging* adds Debug, and
`TOUCAN_LOG_LEVEL` overrides both.

## Writing a log call

- Use a message template with named holes, not string interpolation: `logger.LogWarning(ex, "Could not read {File}", path)`.
  Interpolation builds the string even when the level is off, and the template is what groups similar lines.
- Pass the exception as the first argument, not `ex.Message` inside the text. The stack trace is what makes the log useful.
- For a line on a hot path (per key, per file in a scan) use a source-generated method:

  ```csharp
  [LoggerMessage(EventId = 2101, Level = LogLevel.Debug, Message = "Loaded {Count} keys from {File} in {Elapsed} ms")]
  private static partial void LogLoaded(ILogger logger, int count, string file, long elapsed);
  ```

  Existing `Log*` calls don't need rewriting. Use this style for new hot-path logging.

### Event ids

Event ids are optional. When you give one, take it from your area's range so that a search for the id finds every line
of that kind:

| Range | Area |
| --- | --- |
| 1000–1999 | Desktop app (1000 is `ErrorReporter.Handled`, every failure reported through `IErrorReporter`; 1001 is `AppLogging.FallbackEvent`, every entry in `Fallbacks`) |
| 2000–2999 | Core: projects, formats, workspace, sync |
| 3000–3999 | CLI |
| 4000–4999 | Plugin host and built-in plugins |

## Catch blocks

Every `catch` does one of these four things:

1. **Shows the failure and logs it.** In a command, catch only the exceptions you expect (`IOException`,
   `UnauthorizedAccessException`, `HttpRequestException`, a format's own exception…) and hand them to `IErrorReporter`:

   ```csharp
   catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
   {
       await _errors.ShowAsync(ex, "Export", "Export failed");
   }
   ```

   `ShowAsync` logs at Warning, with event id 1000, the calling type as the category and the method name, then shows
   the message box. For a status line or a list of problems, use `Note`, which logs the failure and returns the text to show:
   `StatusText = _errors.Note(ex, "Scan failed");`.

2. **Falls back and logs it.** When a default is a fine answer (settings that don't parse, a layout that can't be
   saved), log at Warning and go on. When the user would notice what is missing (their settings, accounts, memory or
   sync state), record it in `Fallbacks.Shared` instead: the desktop app logs every entry at Warning under
   `Toucan.Fallback` (event 1001) and lists them in one notice after start. A file that can't be parsed goes through
   `CorruptFile.SetAside`, which moves it to `<file>.corrupt-<time>` and records the fallback in one call:

   ```csharp
   catch (JsonException ex)
   {
       CorruptFile.SetAside(path, "Settings", "could not be read; Toucan started with the default settings", ex);
   }
   ```

   Core code may record fallbacks before the log sink exists; `AppLogging.Start` writes the earlier ones first.

3. **Rethrows.** `throw;` to keep the stack, or wrap the exception with it as the inner exception.

4. **Ignores it, with a comment saying why.** Only for failures that are expected, harmless and frequent, such as a
   file deleted between listing a folder and reading it, a culture code that isn't a real culture, or a cancelled
   operation. One line is enough: `// The file went away between the listing and the read; the next scan sees it.`

Do not catch `Exception` without a filter in a command. A bug should reach the global handler, which logs it at
Critical and offers to report it. Recovering from it quietly hides it. The exceptions are the last-resort paths that
must not fail: quitting, the crash handler and plugin loading. There, catch everything and log at Error.

`OperationCanceledException` is not a failure. Catch it to reset state or say "Cancelled", and don't log it.

## Updates and versions

- The first line of every session is `Toucan <version> starting`, with the full version (`1.0.0-rc.1`).
- At start, `Toucan.Update` logs a first run, an upgrade (`Updated from X to Y`) or, at Warning, a downgrade, from
  `version-history.json`. Each update check logs its channel, version and result, or why it failed.
- Crash signatures connect a report to its fix. A `### Fixed` entry in `CHANGELOG.md` for a reported crash or issue
  names the signature and the issue number, for example `(crash-3f9a2b, #123)`. The release notes are the changelog
  section, so a Toucan that crashes with that signature finds the newer release that fixes it and offers it before
  the report form.

## What never goes in a log

The file sink masks what it can recognise (keys registered with `IDiagnosticsService`, bearer tokens, `key=value`
credentials, passwords in URLs, long tokens and the home folder). Don't count on that:

- No API keys, tokens, passwords, cookies or authorization headers, even partly masked.
- No translation values or source text: they are the user's content. Log the key, the language and the file.
- No request or response bodies from providers or content sources. Log the status code and the service.
- No personal data such as e-mail addresses or account names. Log that an account was used, not which one.
- Full paths are fine: the home folder is replaced with `~`.

## Tests

Tests never write to the user's log folder: `AppLogging` only starts from `Program.Main`. To check what was logged,
give the code an `ILoggerFactory` that records entries. `ErrorReporterTests` shows how.
