using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;

namespace Toucan.Avalonia.Services;

/// <summary>
/// Reports a failure the app expected and recovered from, such as a file that could not be read or a provider that
/// refused a request: it is logged at Warning with its exception, then shown to the user.
/// </summary>
/// <remarks>
/// Use it in the catch blocks of commands that filter for the exceptions they expect. Anything else is a bug and is
/// left to the global handler, which logs it at Critical and offers to report it. See <c>docs/logging.md</c>.
/// </remarks>
public interface IErrorReporter
{
    /// <summary>Logs the failure and shows it in a message box titled <paramref name="title"/>.</summary>
    /// <param name="failure">The exception that was caught.</param>
    /// <param name="title">The message box title, usually the command's name.</param>
    /// <param name="summary">What failed, shown before the exception's message ("Export failed"); null shows the exception's message alone.</param>
    /// <param name="source">Filled in by the compiler: the calling file, used as the log category.</param>
    /// <param name="member">Filled in by the compiler: the calling method, written to the log.</param>
    Task ShowAsync(Exception failure, string title, string? summary = null, [CallerFilePath] string source = "", [CallerMemberName] string member = "");

    /// <summary>Logs the failure and returns the text to show inline, in a status line or a list of problems.</summary>
    /// <param name="failure">The exception that was caught.</param>
    /// <param name="summary">What failed, shown before the exception's message; null returns the exception's message alone.</param>
    /// <param name="source">Filled in by the compiler: the calling file, used as the log category.</param>
    /// <param name="member">Filled in by the compiler: the calling method, written to the log.</param>
    string Note(Exception failure, string? summary = null, [CallerFilePath] string source = "", [CallerMemberName] string member = "");
}

/// <summary>The app's <see cref="IErrorReporter"/>: logs through the app's logger, shows through its message boxes.</summary>
/// <param name="messages">Where <see cref="ShowAsync"/> shows the failure; null logs it only.</param>
/// <param name="loggers">The logger factory; null logs through <see cref="AppLogging"/>, which is silent in tests.</param>
public sealed class ErrorReporter(IAsyncMessageService? messages = null, ILoggerFactory? loggers = null) : IErrorReporter
{
    /// <summary>The event id every reported failure is logged with, so they can be found in the log.</summary>
    public static readonly EventId Handled = new(1000, "HandledFailure");

    /// <summary>A reporter that only logs, for views and item view models that show failures themselves.</summary>
    public static IErrorReporter LogOnly { get; } = new ErrorReporter();

    /// <inheritdoc />
    public async Task ShowAsync(Exception failure, string title, string? summary = null, [CallerFilePath] string source = "", [CallerMemberName] string member = "")
    {
        var text = Note(failure, summary ?? title, source, member);
        if (messages is not null) await messages.ShowMessageAsync(summary is null ? failure.Message : text, title).ConfigureAwait(true);
    }

    /// <inheritdoc />
    public string Note(Exception failure, string? summary = null, [CallerFilePath] string source = "", [CallerMemberName] string member = "")
    {
        ArgumentNullException.ThrowIfNull(failure);
        var category = Category(source);
        var what = summary ?? "Failed";
        var line = $"{what} ({member}): {failure.GetType().Name}: {failure.Message}";
        if (loggers is not null)
        {
            var logger = loggers.CreateLogger(category);
            if (logger.IsEnabled(LogLevel.Warning)) logger.Log(LogLevel.Warning, Handled, failure, "{Message}", line);
        }
        else
        {
            AppLogging.Handled(category, line, failure);
        }
        return summary is null ? failure.Message : $"{summary}: {failure.Message}";
    }

    /// <summary>"Toucan.MainWindowViewModel" for ".../ViewModels/MainWindowViewModel.File.cs": the type, not the partial file.</summary>
    internal static string Category(string source)
    {
        var name = Path.GetFileName(source.Replace('\\', '/'));
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        if (dot > 0) name = name[..dot];
        return string.IsNullOrEmpty(name) ? "Toucan" : "Toucan." + name;
    }
}
