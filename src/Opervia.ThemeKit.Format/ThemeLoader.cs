using System.Text.Json;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// Reads a theme package from disk into a <see cref="Theme"/>. It reports only what it cannot read
/// (missing manifest, invalid JSON, malformed front matter); semantic checks belong to the validator.
/// </summary>
public static class ThemeLoader
{
    public const string ManifestFileName = "theme.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
    };

    /// <exception cref="DirectoryNotFoundException">The theme directory does not exist.</exception>
    public static ThemeLoadResult Load(string themeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(themeDirectory);
        var root = Path.GetFullPath(themeDirectory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Theme directory not found: {root}");
        }

        var problems = new List<Problem>();
        var manifest = LoadManifest(root, problems);
        var layouts = LoadLayouts(root, problems);
        var components = LoadComponents(root, problems);
        var snippets = LoadSnippets(root);
        var assets = ListAssets(root);

        var theme = manifest is null ? null : new Theme(manifest, layouts, components, snippets, assets);
        return new ThemeLoadResult(theme, problems);
    }

    private static ThemeManifest? LoadManifest(string root, List<Problem> problems)
    {
        var file = Path.Combine(root, ManifestFileName);
        if (!File.Exists(file))
        {
            problems.Add(new Problem(ManifestFileName, ProblemCodes.ThemeMissingManifest, "theme.json is required at the theme root."));
            return null;
        }

        return ParseJson<ThemeManifest>(File.ReadAllText(file), ManifestFileName, firstLine: 1, ProblemCodes.ThemeInvalidJson, problems);
    }

    private static Dictionary<string, Layout> LoadLayouts(string root, List<Problem> problems)
    {
        var layouts = new Dictionary<string, Layout>(StringComparer.Ordinal);
        foreach (var file in FilesIn(Path.Combine(root, "layouts"), "*.liquid"))
        {
            var layout = LoadLayout(root, file, problems);
            if (layout is not null)
            {
                layouts[layout.Name] = layout;
            }
        }

        return layouts;
    }

    private static Layout? LoadLayout(string root, string file, List<Problem> problems)
    {
        var path = RelativePath(root, file);
        var name = Path.GetFileNameWithoutExtension(file);
        var text = File.ReadAllText(file);

        var split = FrontMatter.Split(text);
        switch (split.Kind)
        {
            case FrontMatterKind.None:
                return new Layout(name, path, LayoutFrontMatter.Empty, text, BodyStartLine: 1);

            case FrontMatterKind.Unclosed:
                problems.Add(new Problem($"{path}:1", ProblemCodes.LayoutInvalidFrontMatter,
                    "Front matter opens with '---' on line 1 but has no closing '---' line."));
                return null;

            default:
                var frontMatter = ParseJson<LayoutFrontMatter>(split.Json, path, firstLine: 2, ProblemCodes.LayoutInvalidFrontMatter, problems);
                return frontMatter is null ? null : new Layout(name, path, frontMatter, split.Body, split.BodyStartLine);
        }
    }

    private static Dictionary<string, Component> LoadComponents(string root, List<Problem> problems)
    {
        var components = new Dictionary<string, Component>(StringComparer.Ordinal);
        var componentsDir = Path.Combine(root, "components");
        if (!Directory.Exists(componentsDir))
        {
            return components;
        }

        foreach (var dir in Directory.EnumerateDirectories(componentsDir).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(dir);

            var templateFile = Path.Combine(dir, $"{name}.liquid");
            string? templatePath = null, template = null;
            if (File.Exists(templateFile))
            {
                templatePath = RelativePath(root, templateFile);
                template = File.ReadAllText(templateFile);
            }

            var schemaFile = Path.Combine(dir, $"{name}.schema.json");
            string? schemaPath = null;
            ComponentSchema? schema = null;
            if (File.Exists(schemaFile))
            {
                schemaPath = RelativePath(root, schemaFile);
                schema = ParseJson<ComponentSchema>(File.ReadAllText(schemaFile), schemaPath, firstLine: 1, ProblemCodes.ThemeInvalidJson, problems);
            }

            components[name] = new Component(name, templatePath, template, schemaPath, schema);
        }

        return components;
    }

    private static Dictionary<string, string> LoadSnippets(string root)
    {
        var snippets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in FilesIn(Path.Combine(root, "snippets"), "*.liquid"))
        {
            snippets[Path.GetFileNameWithoutExtension(file)] = File.ReadAllText(file);
        }

        return snippets;
    }

    private static List<string> ListAssets(string root)
    {
        var assetsDir = Path.Combine(root, "assets");
        if (!Directory.Exists(assetsDir))
        {
            return [];
        }

        return Directory.EnumerateFiles(assetsDir, "*", SearchOption.AllDirectories)
            .Select(file => RelativePath(assetsDir, file))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <param name="firstLine">1-based line in the file where <paramref name="json"/> starts.</param>
    private static T? ParseJson<T>(string json, string path, int firstLine, string code, List<Problem> problems)
        where T : class
    {
        try
        {
            var value = JsonSerializer.Deserialize<T>(json, JsonOptions);
            if (value is null)
            {
                problems.Add(new Problem(path, code, "Expected a JSON object but found null."));
            }

            return value;
        }
        catch (JsonException ex)
        {
            var located = ex.LineNumber is { } line ? $"{path}:{line + firstLine}" : path;
            problems.Add(new Problem(located, code, DescribeJsonError(ex)));
            return null;
        }
    }

    /// <summary>Strips System.Text.Json's 0-based position suffix; the path already carries the 1-based line.</summary>
    private static string DescribeJsonError(JsonException ex)
    {
        var message = ex.Message;
        foreach (var marker in (ReadOnlySpan<string>)[" Path: ", " LineNumber: "])
        {
            var index = message.IndexOf(marker, StringComparison.Ordinal);
            if (index >= 0)
            {
                message = message[..index];
            }
        }

        message = message.Trim();
        return ex.Path is { Length: > 1 } jsonPath ? $"{message} (at {jsonPath})" : message;
    }

    private static IEnumerable<string> FilesIn(string directory, string pattern) =>
        Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly).Order(StringComparer.Ordinal)
            : [];

    private static string RelativePath(string root, string file) =>
        Path.GetRelativePath(root, file).Replace('\\', '/');
}
