using Microsoft.Win32.SafeHandles;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// A file from a theme's <c>assets/</c> folder, served at <c>/assets/&lt;path&gt;</c> (spec "Dev server").
/// </summary>
public sealed record ThemeAsset
{
    internal ThemeAsset(string path, string contentType, ReadOnlyMemory<byte> content)
    {
        Path = path;
        ContentType = contentType;
        Content = content;
    }

    /// <summary>The file's path relative to the theme root, with forward slashes, e.g. <c>assets/img/logo.png</c>.</summary>
    public string Path { get; }

    /// <summary>The HTTP content type for its extension, e.g. <c>text/css; charset=utf-8</c>; <c>application/octet-stream</c> when unknown.</summary>
    public string ContentType { get; }

    /// <summary>The file's bytes.</summary>
    public ReadOnlyMemory<byte> Content { get; }
}

/// <summary>
/// Finding an asset, shared by the dev server and <c>ThemeCheckResult.FindAsset</c>. The path given is an
/// <see cref="ThemeRequest.AssetPath"/>, which <see cref="ThemeRoutes.Match(string)"/> has already checked segment by segment.
/// </summary>
internal static class ThemeAssets
{
    public const string Folder = "assets";

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".css"] = "text/css; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".txt"] = "text/plain; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".ico"] = "image/x-icon",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
    };

    public static string ContentType(string path) =>
        ContentTypes.GetValueOrDefault(System.IO.Path.GetExtension(path), "application/octet-stream");

    /// <summary>The asset from a package's checked files, or null.</summary>
    public static ThemeAsset? FromFiles(ThemeFiles files, string assetPath)
    {
        if (!ThemeRoutes.IsSafeAssetPath(assetPath))
        {
            return null;
        }

        var entry = $"{Folder}/{assetPath}";
        return files.Contains(entry) ? new ThemeAsset(entry, ContentType(entry), files[entry]) : null;
    }

    /// <summary>
    /// The asset from a theme folder on disk, or null. The file must be inside the theme's <c>assets/</c> folder, and
    /// neither it, nor <c>assets/</c>, nor any folder between them may be a link (AGENTS.md §6.4). The file is opened
    /// once and the opened file is checked (<see cref="IsAssetFile"/>) before it is read from that same stream, so a
    /// link swapped in after a check can't make it read anything else.
    /// </summary>
    public static ThemeAsset? FromFolder(string themeRoot, string assetPath)
    {
        if (!ThemeRoutes.IsSafeAssetPath(assetPath))
        {
            return null;
        }

        var segments = assetPath.Split('/');
        var assetsRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(themeRoot, Folder));
        var file = System.IO.Path.GetFullPath(System.IO.Path.Combine([assetsRoot, .. segments]));

        // Refusals by path alone. They only spare opening what is refused anyway (a link's target is never opened when
        // nothing races); the check of the opened file below is what guards.
        if (!IsInside(assetsRoot, file) || !File.Exists(file) || IsLinked(assetsRoot, file))
        {
            return null;
        }

        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!IsAssetFile(stream.SafeFileHandle, themeRoot, segments))
            {
                return null;
            }

            using var content = new MemoryStream();
            stream.CopyTo(content);
            return new ThemeAsset($"{Folder}/{assetPath}", ContentType(file), content.ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // gone, a folder, or locked since the checks above
        }
    }

    /// <summary>
    /// Whether the open file is the asset <paramref name="segments"/> of the theme at <paramref name="themeRoot"/>: its
    /// real path must be exactly the theme folder's real path, then <c>assets</c>, then the segments. Any link at or
    /// below <c>assets</c> resolves to a different path, and so does any file outside it. The theme folder itself may be
    /// reached through a link, as before.
    /// </summary>
    internal static bool IsAssetFile(SafeFileHandle opened, string themeRoot, IReadOnlyList<string> segments)
    {
        if (RealPath.Of(opened) is not { } real || RealPath.OfFolder(themeRoot) is not { } root)
        {
            return false;
        }

        var separator = System.IO.Path.DirectorySeparatorChar;
        var expected = string.Join(separator, [root.TrimEnd(separator), Folder, .. segments]);
        return string.Equals(real, expected, PathComparison);
    }

    /// <summary>Case-insensitive on Windows and macOS, whose file systems are, so a different spelling can't step outside.</summary>
    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Whether the full path <paramref name="file"/> is strictly inside the full path <paramref name="root"/>.</summary>
    private static bool IsInside(string root, string file) =>
        file.StartsWith(root + System.IO.Path.DirectorySeparatorChar, PathComparison);

    /// <summary>Whether the file, or any folder between it and <paramref name="root"/>, is a symbolic link.</summary>
    private static bool IsLinked(string root, string file)
    {
        if (new FileInfo(file).LinkTarget is not null)
        {
            return true;
        }

        for (var dir = System.IO.Path.GetDirectoryName(file); dir is not null && dir.Length > root.Length; dir = System.IO.Path.GetDirectoryName(dir))
        {
            if (new DirectoryInfo(dir).LinkTarget is not null)
            {
                return true;
            }
        }

        return new DirectoryInfo(root).LinkTarget is not null;
    }
}
