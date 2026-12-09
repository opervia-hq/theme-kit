namespace Opervia.ThemeKit.Format;

/// <summary>
/// Reads a theme into a <see cref="Theme"/>, from a folder on disk or from <see cref="ThemeFiles"/> (a package's
/// contents). It reports only what it cannot read (missing manifest, invalid JSON, malformed front matter); semantic
/// checks belong to the validator. Both sources go through the same code, so a package loads exactly as its folder did.
/// </summary>
internal static class ThemeLoader
{
    public const string ManifestFileName = "theme.json";

    /// <exception cref="DirectoryNotFoundException">The theme directory does not exist.</exception>
    public static ThemeLoadResult Load(string themeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(themeDirectory);
        var root = Path.GetFullPath(themeDirectory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Theme directory not found: {root}");
        }

        return Load(new FolderSource(root));
    }

    /// <summary>Loads a theme from files already in memory, e.g. a package's (<see cref="ThemePackage.Read"/>).</summary>
    public static ThemeLoadResult Load(ThemeFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return Load(new FilesSource(files));
    }

    private static ThemeLoadResult Load(ISource source)
    {
        var problems = new List<Problem>();
        var manifest = LoadManifest(source, problems);
        var layouts = LoadLayouts(source, problems);
        var components = LoadComponents(source, problems);
        var snippets = LoadSnippets(source);
        var assets = source.FilesUnder("assets").Order(StringComparer.Ordinal).ToList();

        var dataSchemas = LoadDataSchemas(source, problems);

        var theme = manifest is null ? null : new Theme(manifest, layouts, components, snippets, assets) { DataSchemas = dataSchemas };
        return new ThemeLoadResult(theme, problems);
    }

    private static ThemeManifest? LoadManifest(ISource source, List<Problem> problems)
    {
        if (source.ReadText(ManifestFileName) is not { } text)
        {
            problems.Add(new Problem(ManifestFileName, ProblemCodes.ThemeMissingManifest, "theme.json is required at the theme root."));
            return null;
        }

        return StrictJson.Parse<ThemeManifest>(text, ManifestFileName, firstLine: 1, ProblemCodes.ThemeInvalidJson, problems, warnUnknown: true);
    }

    private static Dictionary<string, Layout> LoadLayouts(ISource source, List<Problem> problems)
    {
        var layouts = new Dictionary<string, Layout>(StringComparer.Ordinal);
        foreach (var file in source.FilesIn("layouts", ".liquid").Order(StringComparer.Ordinal))
        {
            var path = $"layouts/{file}";
            var layout = LoadLayout(path, Path.GetFileNameWithoutExtension(file), source.ReadText(path)!, problems);
            if (layout is not null)
            {
                layouts[layout.Name] = layout;
            }
        }

        return layouts;
    }

    private static Layout? LoadLayout(string path, string name, string text, List<Problem> problems)
    {
        var split = FrontMatter.Split(text);
        switch (split.Kind)
        {
            case FrontMatterKind.None:
                return new Layout(name, path, LayoutFrontMatter.Empty, text, BodyStartLine: 1);

            case FrontMatterKind.Unclosed:
                problems.Add(new Problem($"{path}:1", ProblemCodes.LayoutInvalidFrontMatter, "Front matter opens with '---' on line 1 but has no closing '---' line."));
                return null;

            default:
                var frontMatter = StrictJson.Parse<LayoutFrontMatter>(split.Json, path, firstLine: 2, ProblemCodes.LayoutInvalidFrontMatter, problems, warnUnknown: true);
                return frontMatter is null ? null : new Layout(name, path, frontMatter, split.Body, split.BodyStartLine);
        }
    }

    private static Dictionary<string, Component> LoadComponents(ISource source, List<Problem> problems)
    {
        var components = new Dictionary<string, Component>(StringComparer.Ordinal);
        foreach (var name in source.FoldersIn("components").Order(StringComparer.Ordinal))
        {
            var templatePath = $"components/{name}/{name}.liquid";
            var template = source.ReadText(templatePath);

            var schemaPath = $"components/{name}/{name}.schema.json";
            ComponentSchema? schema = null;
            var schemaText = source.ReadText(schemaPath);
            if (schemaText is not null)
            {
                schema = StrictJson.Parse<ComponentSchema>(schemaText, schemaPath, firstLine: 1, ProblemCodes.ThemeInvalidJson, problems, warnUnknown: true);
            }

            components[name] = new Component(
                name,
                template is null ? null : templatePath,
                template,
                schemaText is null ? null : schemaPath,
                schema);
        }

        return components;
    }

    /// <summary><c>data/&lt;list&gt;.schema.json</c>, directly inside <c>data/</c>. A file that can't be read is <c>data.invalid_schema</c>.</summary>
    private static Dictionary<string, DataSchemaFile> LoadDataSchemas(ISource source, List<Problem> problems)
    {
        var schemas = new Dictionary<string, DataSchemaFile>(StringComparer.Ordinal);
        foreach (var file in source.FilesIn(DataSchemaFile.Folder, DataSchemaFile.Suffix).Order(StringComparer.Ordinal))
        {
            var list = file[..^DataSchemaFile.Suffix.Length];
            var path = $"{DataSchemaFile.Folder}/{file}";
            var schema = StrictJson.Parse<DataSchema>(source.ReadText(path)!, path, firstLine: 1, ProblemCodes.DataInvalidSchema, problems, warnUnknown: true);
            schemas[list] = new DataSchemaFile(list, path, schema);
        }

        return schemas;
    }

    private static Dictionary<string, string> LoadSnippets(ISource source)
    {
        var snippets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in source.FilesIn("snippets", ".liquid").Order(StringComparer.Ordinal))
        {
            snippets[Path.GetFileNameWithoutExtension(file)] = source.ReadText($"snippets/{file}")!;
        }

        return snippets;
    }

    /// <summary>Where a theme's files come from. Paths are theme-relative with forward slashes.</summary>
    private interface ISource
    {
        /// <summary>The file's text (UTF-8, a byte order mark honoured and dropped), or null if there is no such file.</summary>
        string? ReadText(string path);

        /// <summary>Names of the files directly inside <paramref name="folder"/> whose names end in <paramref name="suffix"/>.</summary>
        IEnumerable<string> FilesIn(string folder, string suffix);

        /// <summary>Names of the folders directly inside <paramref name="folder"/>.</summary>
        IEnumerable<string> FoldersIn(string folder);

        /// <summary>Every file at any depth under <paramref name="folder"/>, relative to it.</summary>
        IEnumerable<string> FilesUnder(string folder);
    }

    private sealed class FolderSource(string root) : ISource
    {
        public string? ReadText(string path)
        {
            var file = Path.Combine(root, path);
            return File.Exists(file) ? File.ReadAllText(file) : null;
        }

        public IEnumerable<string> FilesIn(string folder, string suffix)
        {
            var directory = Path.Combine(root, folder);
            return Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory, "*" + suffix, SearchOption.TopDirectoryOnly).Select(file => Path.GetFileName(file))
                : [];
        }

        public IEnumerable<string> FoldersIn(string folder)
        {
            var directory = Path.Combine(root, folder);
            return Directory.Exists(directory) ? Directory.EnumerateDirectories(directory).Select(dir => Path.GetFileName(dir)) : [];
        }

        public IEnumerable<string> FilesUnder(string folder)
        {
            var directory = Path.Combine(root, folder);
            return Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(directory, file).Replace('\\', '/'))
                : [];
        }
    }

    private sealed class FilesSource(ThemeFiles files) : ISource
    {
        public string? ReadText(string path)
        {
            if (!files.Contains(path))
            {
                return null;
            }

            // As File.ReadAllText: UTF-8 unless a byte order mark says otherwise, the mark itself dropped.
            using var reader = new StreamReader(new MemoryStream(files[path], writable: false), System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }

        public IEnumerable<string> FilesIn(string folder, string suffix) =>
            Under(folder).Where(rest => !rest.Contains('/') && rest.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

        public IEnumerable<string> FoldersIn(string folder) =>
            Under(folder).Where(rest => rest.Contains('/')).Select(rest => rest[..rest.IndexOf('/')]).Distinct(StringComparer.Ordinal);

        public IEnumerable<string> FilesUnder(string folder) => Under(folder);

        private IEnumerable<string> Under(string folder) =>
            files.Paths.Where(path => path.StartsWith(folder + "/", StringComparison.Ordinal)).Select(path => path[(folder.Length + 1)..]);
    }
}
