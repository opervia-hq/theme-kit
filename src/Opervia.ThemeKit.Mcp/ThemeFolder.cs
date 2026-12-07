using ModelContextProtocol;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Mcp;

/// <summary>
/// The one theme folder this server was started with (AGENTS.md §8, slice 10: reads and writes only inside it).
/// Every path a tool accepts goes through <see cref="Resolve"/>, which refuses anything that could lead outside.
/// <para>
/// Started with a <c>.optheme</c> package instead, the theme is the package (read-only) and the folder is the one that
/// holds it: <c>site</c> and <c>data</c> files are read from there, and only when a tool names them.
/// </para>
/// </summary>
internal sealed class ThemeFolder
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public ThemeFolder(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (ThemePackage.IsPackagePath(full) && File.Exists(full))
        {
            Package = full;
            Root = Path.GetDirectoryName(full)!;
        }
        else
        {
            Root = full;
        }
    }

    /// <summary>The theme folder's full path (for a package, the folder holding it), without a trailing separator.</summary>
    public string Root { get; }

    /// <summary>The package's full path when the server was started with one; otherwise null.</summary>
    public string? Package { get; }

    /// <summary>What to check and render: the package, or the theme folder.</summary>
    public string Theme => Package ?? Root;

    /// <summary>
    /// The full path of <paramref name="relativePath"/> inside the theme folder. Refused (as a tool error): an absolute
    /// or rooted path, a path that leads outside the folder (for example through <c>..</c>), and a path through a link
    /// (symbolic link or junction), even one that stays inside, because its target can change.
    /// A backslash is a separator on every OS, and a drive prefix (<c>C:</c>) is rooted on every OS, so a path is
    /// refused or accepted the same way on Windows, Linux and macOS.
    /// </summary>
    /// <param name="what">What the path is for, used in the error, e.g. <c>site</c>.</param>
    /// <exception cref="McpException">The path is refused.</exception>
    public string Resolve(string relativePath, string what)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Contains('\0'))
        {
            throw Refused(what, relativePath, "it is empty or contains a NUL character");
        }

        var path = relativePath.Replace('\\', '/');
        if (Path.IsPathRooted(path) || path.StartsWith('/') || HasDrivePrefix(path))
        {
            throw Refused(what, relativePath, "it must be relative to the theme folder, e.g. site.json");
        }

        var full = Path.GetFullPath(Path.Combine(Root, path));
        if (!full.StartsWith(Root + Path.DirectorySeparatorChar, PathComparison))
        {
            throw Refused(what, relativePath, "it leads outside the theme folder");
        }

        // Each existing part below the root, from the top down: none may be a link.
        for (var part = full; !string.Equals(part, Root, PathComparison); part = Path.GetDirectoryName(part)!)
        {
            if ((File.Exists(part) || Directory.Exists(part)) && File.GetAttributes(part).HasFlag(FileAttributes.ReparsePoint))
            {
                throw Refused(what, relativePath, "it goes through a link (symbolic link or junction)");
            }
        }

        return full;
    }

    /// <summary>The theme-relative path of a full path inside the folder, with forward slashes.</summary>
    public string Relative(string fullPath) => Path.GetRelativePath(Root, fullPath).Replace('\\', '/');

    private static bool HasDrivePrefix(string path) => path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':';

    private static McpException Refused(string what, string path, string reason) =>
        new($"{what} \"{path}\" was refused: {reason}. Tools only read and write inside the theme folder this server was started with.");
}
