namespace Toucan.Core.Models;

/// <summary>
/// The project compared with the open one: another folder with the same keys (two releases, two branches, a vendor's
/// language pack), shown read-only beside it. Stored in <c>toucan.tproj</c> as <c>compare</c>.
/// </summary>
public sealed class CompareSettings
{
    /// <summary>The compared folder, relative to the project folder when it was given inside the same parent tree; may be absolute.</summary>
    public string Folder { get; set; } = string.Empty;

    /// <summary>
    /// Which compared language each language of this project is compared with (this project's code → the compared project's
    /// code). A language without an entry is compared with the same code.
    /// </summary>
    public Dictionary<string, string> Languages { get; set; } = new(StringComparer.Ordinal);

    /// <summary>The compared folder as a full path, resolved against <paramref name="projectPath"/> when relative.</summary>
    public string FullFolder(string projectPath) =>
        System.IO.Path.GetFullPath(System.IO.Path.IsPathRooted(Folder) ? Folder : System.IO.Path.Combine(projectPath, Folder));

    /// <summary>
    /// The value to store for <paramref name="folder"/>: relative to <paramref name="projectPath"/>, so the link survives
    /// moving both folders together, unless the two only share the file system root.
    /// </summary>
    public static string StoredFolder(string projectPath, string folder)
    {
        var full = System.IO.Path.GetFullPath(folder);
        var relative = System.IO.Path.GetRelativePath(System.IO.Path.GetFullPath(projectPath), full);
        var root = System.IO.Path.GetPathRoot(full) ?? string.Empty;
        var shared = relative.Split(System.IO.Path.DirectorySeparatorChar).TakeWhile(s => s == "..").Count();
        var depth = System.IO.Path.GetFullPath(projectPath).TrimEnd(System.IO.Path.DirectorySeparatorChar)[root.Length..]
            .Split(System.IO.Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Length;
        return System.IO.Path.IsPathRooted(relative) || shared >= depth ? full : relative.Replace('\\', '/');
    }
}
