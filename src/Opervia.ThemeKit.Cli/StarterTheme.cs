using System.Reflection;

namespace Opervia.ThemeKit.Cli;

/// <summary>The starter theme (<c>templates/starter</c>), embedded in the tool at build time.</summary>
internal static class StarterTheme
{
    private const string Prefix = "starter/";

    /// <summary>Each file's path relative to the theme root (forward slashes) and its bytes, in path order.</summary>
    public static IEnumerable<(string Path, byte[] Content)> Files()
    {
        var assembly = typeof(StarterTheme).Assembly;
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            yield return (name[Prefix.Length..].Replace('\\', '/'), buffer.ToArray());
        }
    }

    /// <summary>Writes the starter into <paramref name="directory"/>, which must not exist or be empty.</summary>
    /// <returns>The paths written, relative to <paramref name="directory"/>.</returns>
    public static IReadOnlyList<string> WriteTo(string directory)
    {
        var root = Path.GetFullPath(directory);
        Directory.CreateDirectory(root);
        var written = new List<string>();
        foreach (var (path, content) in Files())
        {
            var target = Path.GetFullPath(Path.Combine(root, path));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Starter file '{path}' would be written outside {root}.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, content);
            written.Add(path);
        }

        return written;
    }
}
