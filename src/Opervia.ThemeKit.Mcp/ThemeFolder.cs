using ModelContextProtocol;

namespace Opervia.ThemeKit.Mcp;

/// <summary>
/// The one theme folder this server was started with (AGENTS.md §8, slice 10: reads and writes only inside it).
/// Every path a tool accepts goes through <see cref="Resolve"/>, which refuses anything that could lead outside.
/// </summary>
internal sealed class ThemeFolder
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public ThemeFolder(string path)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    /// <summary>The theme folder's full path, without a trailing separator.</summary>
    public string Root { get; }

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
