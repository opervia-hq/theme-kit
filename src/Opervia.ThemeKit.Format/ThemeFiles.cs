namespace Opervia.ThemeKit.Format;

/// <summary>
/// The files of a theme that the format defines, read into memory: <c>theme.json</c>, the <c>.liquid</c> files directly
/// inside <c>layouts/</c> and <c>snippets/</c>, each component's <c>&lt;name&gt;.liquid</c> and
/// <c>&lt;name&gt;.schema.json</c>, the <c>.schema.json</c> files directly inside <c>data/</c>, and everything in <c>assets/</c>. Nothing else in the theme folder (a README,
/// <c>site.json</c>, data files, <c>dev/</c>) is included. Paths are relative to the theme root, use forward slashes,
/// and are kept in ordinal order. This is exactly what a package holds.
/// </summary>
internal sealed class ThemeFiles
{
    private readonly SortedDictionary<string, byte[]> files;

    /// <summary>Files given by a host, keyed by path.</summary>
    /// <exception cref="ArgumentException">A path is not a safe package path (<see cref="ThemePackage.IsSafePath"/>).</exception>
    public ThemeFiles(IEnumerable<KeyValuePair<string, byte[]>> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        this.files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (path, content) in files)
        {
            if (!ThemePackage.IsSafePath(path))
            {
                throw new ArgumentException($"\"{path}\" is not a safe package path: relative, forward slashes, no empty, \".\" or \"..\" segments.", nameof(files));
            }

            this.files.Add(path, content);
        }
    }

    /// <summary>Every path, in ordinal order.</summary>
    public IReadOnlyCollection<string> Paths => files.Keys;

    public int Count => files.Count;

    /// <summary>The total size of every file, in bytes.</summary>
    public long TotalBytes => files.Values.Sum(content => (long)content.Length);

    public bool Contains(string path) => files.ContainsKey(path);

    /// <exception cref="KeyNotFoundException">There is no such file.</exception>
    public byte[] this[string path] => files[path];

    /// <summary>
    /// Reads the files the format defines from a theme folder. Symbolic links and junctions are never followed or read:
    /// each one met is a <see cref="ProblemCodes.PackageUnsafePath"/> problem, and so is a file name that can't be a
    /// package path (a backslash or colon in a name).
    /// </summary>
    /// <exception cref="DirectoryNotFoundException">The theme directory does not exist.</exception>
    public static ThemeFilesResult FromFolder(string themeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(themeDirectory);
        var root = Path.GetFullPath(themeDirectory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Theme directory not found: {root}");
        }

        var read = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var problems = new List<Problem>();

        AddFile(ThemeLoader.ManifestFileName);
        foreach (var folder in new[] { "layouts", "snippets" })
        {
            if (Folder(folder) is { } directory)
            {
                foreach (var file in Directory.EnumerateFiles(directory, "*.liquid", SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal))
                {
                    AddFile($"{folder}/{Path.GetFileName(file)}");
                }
            }
        }

        if (Folder("components") is { } components)
        {
            foreach (var directory in Directory.EnumerateDirectories(components).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(directory);
                if (Folder($"components/{name}") is not null)
                {
                    AddFile($"components/{name}/{name}.liquid");
                    AddFile($"components/{name}/{name}.schema.json");
                }
            }
        }

        if (Folder(DataSchemaFile.Folder) is { } data)
        {
            foreach (var file in Directory.EnumerateFiles(data, "*" + DataSchemaFile.Suffix, SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal))
            {
                AddFile($"{DataSchemaFile.Folder}/{Path.GetFileName(file)}");
            }
        }

        AddTree("assets");

        return new ThemeFilesResult(new ThemeFiles(read), problems);

        // A folder under the root that exists and isn't a link; a link is a problem.
        string? Folder(string relative)
        {
            var full = Path.Combine(root, relative);
            if (!Directory.Exists(full))
            {
                return null;
            }

            if (IsLink(full))
            {
                problems.Add(LinkProblem(relative));
                return null;
            }

            return full;
        }

        void AddFile(string relative)
        {
            var full = Path.Combine(root, relative);
            if (!File.Exists(full))
            {
                return;
            }

            if (IsLink(full))
            {
                problems.Add(LinkProblem(relative));
            }
            else if (!ThemePackage.IsSafePath(relative))
            {
                problems.Add(new Problem(relative, ProblemCodes.PackageUnsafePath, "This file name can't be stored in a package: rename it without backslashes, colons or control characters."));
            }
            else
            {
                read[relative] = File.ReadAllBytes(full);
            }
        }

        void AddTree(string relative)
        {
            if (Folder(relative) is not { } directory)
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal))
            {
                AddFile($"{relative}/{Path.GetFileName(file)}");
            }

            foreach (var child in Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal))
            {
                AddTree($"{relative}/{Path.GetFileName(child)}");
            }
        }
    }

    private static bool IsLink(string path) => File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    private static Problem LinkProblem(string relative) =>
        new(relative, ProblemCodes.PackageUnsafePath, "This is a symbolic link or junction. A package holds only real files inside the theme folder: replace the link with a copy.");
}

/// <summary>Result of <see cref="ThemeFiles.FromFolder"/>: the files it could read and the links or names it refused.</summary>
internal sealed record ThemeFilesResult(ThemeFiles Files, IReadOnlyList<Problem> Problems);
