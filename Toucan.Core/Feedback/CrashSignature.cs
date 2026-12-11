using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Toucan.Core.Feedback;

/// <summary>
/// A short code that is the same for every occurrence of one bug, such as <c>crash-3f9a2b</c>: a hash of the exception
/// type and the top stack frames, without the message, file paths, line numbers or compiler-generated numbering.
/// It goes into crash reports so duplicates can be found on GitHub and the same crash is not asked about twice.
/// </summary>
public static partial class CrashSignature
{
    /// <summary>The start of every signature; also what the issue search looks for.</summary>
    public const string Prefix = "crash-";

    /// <summary>How many frames count. More would split one bug reached from two callers into two signatures.</summary>
    public const int FrameCount = 3;

    /// <summary>
    /// The signature of an exception's text, as <see cref="Exception.ToString"/> or the crash marker writes it.
    /// Null when the text holds no exception type.
    /// </summary>
    public static string? Compute(string? exceptionText)
    {
        if (string.IsNullOrWhiteSpace(exceptionText)) return null;
        var lines = exceptionText.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        var type = lines.Select(l => ExceptionType().Match(l)).FirstOrDefault(m => m.Success)?.Groups[1].Value;
        if (type is null) return null;

        // The outermost stack: inner exceptions come after "--- End of inner exception stack trace ---" and repeat callers.
        var frames = lines.TakeWhile(l => !l.StartsWith("--- End of inner", StringComparison.Ordinal))
            .Where(l => l.StartsWith("at ", StringComparison.Ordinal))
            .Select(Normalize)
            .Where(f => f.Length > 0)
            .ToList();
        // Toucan's own frames say where the bug is; framework frames above them are the same for many bugs.
        var own = frames.Where(f => f.StartsWith("Toucan.", StringComparison.Ordinal)).ToList();
        var chosen = (own.Count > 0 ? own : frames).Take(FrameCount);

        var key = string.Join('\n', new[] { type }.Concat(chosen));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Prefix + Convert.ToHexStringLower(hash)[..6];
    }

    /// <summary>The signature of an exception.</summary>
    public static string? Compute(Exception? exception) => exception is null ? null : Compute(exception.ToString());

    /// <summary><c>at A.B.&lt;SaveAsync&gt;d__12.MoveNext() in /src/B.cs:line 40</c> → <c>A.B.SaveAsync</c>.</summary>
    internal static string Normalize(string frame)
    {
        var text = frame[3..];
        var location = text.IndexOf(" in ", StringComparison.Ordinal);
        if (location >= 0) text = text[..location];
        var args = text.IndexOf('(', StringComparison.Ordinal);
        if (args >= 0) text = text[..args];
        // Async state machines and lambdas: <SaveAsync>d__12.MoveNext → SaveAsync, <>c__DisplayClass5_0.<Load>b__0 → Load.
        text = StateMachine().Replace(text, "$1");
        text = Lambda().Replace(text, string.Empty);
        return text.Trim('.');
    }

    [GeneratedRegex(@"^(?:--->\s*)?([A-Za-z_][\w.`+]*(?:Exception|Error))(?::|$)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ExceptionType();

    [GeneratedRegex(@"<([^<>]+)>[a-z]__\d+(?:_\d+)?(?:\.MoveNext)?", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex StateMachine();

    [GeneratedRegex(@"<>c(?:__DisplayClass\d+_\d+)?\.?", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Lambda();
}
