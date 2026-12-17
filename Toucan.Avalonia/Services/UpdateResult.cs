using System.Diagnostics;
using System.Globalization;
using Toucan.Core.Services;
using Toucan.Core.Updates;

namespace Toucan.Avalonia.Services;

internal sealed record UpdateResult(string From, string To, string Kind, string Step, string? Stage, string? FailedAt = null)
{
    internal static string Location => Path.Combine(UserDataFolder.Root, "Toucan", "update-result");

    internal static void Begin(string path, string from, string to, string kind, string step)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N");
        File.WriteAllLines(temp, [$"from={from}", $"to={to}", $"kind={kind}", $"step={step}", $"pid={Environment.ProcessId}"]);
        File.Move(temp, path, true);
    }

    internal static UpdateResult? Take(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            if (new FileInfo(path).Length > 16384) return null;
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var line in File.ReadLines(path))
            {
                var split = line.IndexOf('=', StringComparison.Ordinal);
                if (line == "step=failed" && fields.TryGetValue("step", out var last)) fields["failedAt"] = last;
                if (split > 0) fields[line[..split]] = line[(split + 1)..];
            }
            if (!fields.TryGetValue("step", out var step) || !fields.TryGetValue("kind", out var kind) ||
                !ReleaseVersion.TryParse(fields.GetValueOrDefault("from"), out var from) ||
                !ReleaseVersion.TryParse(fields.GetValueOrDefault("to"), out var to) ||
                !to.ToString().All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) return null;
            if (step is not ("done" or "skipped" or "failed") &&
                int.TryParse(fields.GetValueOrDefault("pid"), CultureInfo.InvariantCulture, out var pid))
            {
                try { using var process = Process.GetProcessById(pid); if (!process.HasExited) return null; }
                catch (ArgumentException) { }
            }
            File.Delete(path);
            return new(from.ToString(), to.ToString(), kind, step, fields.GetValueOrDefault("stage"), fields.GetValueOrDefault("failedAt"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AppLogging.Handled("Toucan.Update", "Cannot read update result.", ex);
            return null;
        }
    }

    internal bool Installed(string current) => Step == "done" && To == current;

    internal void Clean(UpdateInstaller? install, string current)
    {
        if (Stage is null || install?.Kind != Kind || (Step == "done" ? To : From) != current) return;
        var prefix = install.Root + ".update-";
        if (!Stage.StartsWith(prefix, StringComparison.Ordinal) || Stage.Length - prefix.Length is not (8 or 36)
            || !Stage[prefix.Length..].All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return;
        try
        {
            var dir = new DirectoryInfo(Stage);
            // An interrupted swap can leave the only good copy here. Never discard it on failure.
            if (!dir.Exists || dir.LinkTarget is not null || !File.Exists(Path.Combine(Stage, ".toucan-stage"))
                || (Step != "done" && Directory.Exists(Path.Combine(Stage, "previous")))) return;
            if (dir.EnumerateFileSystemInfos().Any(f => f.Name is not
                (".toucan-stage" or "new" or "new.app" or "mount" or "previous" or "failed"))) return;
            if (Directory.Exists(Path.Combine(Stage, "mount")) && Directory.EnumerateFileSystemEntries(Path.Combine(Stage, "mount")).Any()) return;
            dir.Delete(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLogging.Handled("Toucan.Update", "Cannot remove update staging directory.", ex);
        }
    }
}
