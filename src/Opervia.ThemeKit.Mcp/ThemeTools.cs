using System.ComponentModel;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ModelContextProtocol;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Mcp;

/// <summary>A problem as tools return it. <see cref="Text"/> is the CLI's one-line form.</summary>
internal sealed record ToolProblem(string Path, string Code, string Severity, string Message, string Text)
{
    public static ToolProblem From(Problem problem) =>
        new(problem.Path, problem.Code, problem.IsError ? "error" : "warning", problem.Message, problem.ToString());
}

internal sealed record ValidateThemeResult(bool Valid, int Errors, int Warnings, IReadOnlyList<ToolProblem> Problems);

/// <param name="Html">
/// The page, or null when a problem stopped the render. Always written, also when null: the tool's output schema
/// requires it, and the SDK's options leave null properties out, which made clients reject failed renders.
/// </param>
internal sealed record RenderLayoutResult(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Html,
    IReadOnlyList<ToolProblem> Problems);

internal sealed record ExplainProblemResult(string Code, string Category, string Severity, string RaisedWhen, string Path);

internal sealed record ScaffoldComponentResult(IReadOnlyList<string> Created);

/// <param name="Created">The schema's path, e.g. <c>data/properties.schema.json</c>.</param>
/// <param name="Notes">What the inference couldn't settle, e.g. a field typed text because its values were mixed.</param>
internal sealed record ScaffoldSchemaResult(string Created, IReadOnlyList<string> Notes);

/// <summary>
/// The six tools (AGENTS.md §8, slice 10; <c>scaffold_schema</c> from decision 0006). A thin front door: each tool calls
/// the same Format and Rendering code as the CLI. The only logic here is mapping paths into <see cref="ThemeFolder"/>
/// and results into plain records.
/// </summary>
internal sealed class ThemeTools(ThemeFolder folder)
{
    public ValidateThemeResult ValidateTheme()
    {
        var check = ThemeCheck.Run(folder.Theme);
        var problems = check.Problems.ToList();

        // Sample data, as validate checks it: the theme folder's data.json, else dev/data.json (none for a package).
        if (check.Theme is { } theme && folder.Package is null && DataLoader.DefaultFile(folder.Root) is { } dataFile
            && DataLoader.Load(folder.Resolve(folder.Relative(dataFile), "data")).Data is { } data)
        {
            problems.AddRange(DataChecker.Check(theme, data, Path.GetFileName(dataFile)));
        }

        return new ValidateThemeResult(!problems.Any(p => p.IsError), problems.Count(p => p.IsError), problems.Count(p => !p.IsError), problems.Select(ToolProblem.From).ToList());
    }

    public async Task<RenderLayoutResult> RenderLayoutAsync(
        [Description("The layout to render: the file name in layouts/ without .liquid, e.g. home.")] string layout,
        [Description("For a record layout: the value of its data.key property, e.g. a slug. Omit for other layouts.")] string? key = null,
        [Description("Site values file, relative to the theme folder. Default: the theme's site.json if it has one, otherwise theme defaults only.")] string? site = null,
        [Description("Data file, relative to the theme folder. Default: the theme's data.json, else its dev/data.json, otherwise no data.")] string? data = null,
        [Description("The site's URL for site.url and the absolute_url filter: an http or https origin, e.g. https://www.example.com. Default: none, so absolute_url leaves paths as they are.")] string? url = null,
        CancellationToken cancellationToken = default)
    {
        // Resolve every path before reading anything, so a refused path never half-runs.
        var siteFile = InputFile(site, SiteLoader.DefaultFileName, "site");
        var dataFile = data is null && folder.Package is null && DataLoader.DefaultFile(folder.Root) is { } fallback
            ? folder.Resolve(folder.Relative(fallback), "data")
            : InputFile(data, DataLoader.DefaultFileName, "data");

        var check = ThemeCheck.Run(folder.Theme);
        var problems = check.Problems.ToList();
        if (check.Renderer is not { } renderer)
        {
            return Result(null);
        }

        var siteConfig = SiteConfig.Empty;
        if (siteFile is not null)
        {
            var loaded = SiteLoader.Load(siteFile);
            problems.AddRange(loaded.Problems);
            if (loaded.Site is null)
            {
                return Result(null);
            }

            siteConfig = loaded.Site;
        }

        var resolution = SiteResolver.Resolve(check.Theme!, siteConfig, siteFile is null ? SiteLoader.DefaultFileName : folder.Relative(siteFile), renderer.SectionIds);
        problems.AddRange(resolution.Problems);

        var dataObject = new JsonObject();
        if (dataFile is not null)
        {
            var loaded = DataLoader.Load(dataFile);
            problems.AddRange(loaded.Problems);
            if (loaded.Data is null)
            {
                return Result(null);
            }

            dataObject = loaded.Data;
            problems.AddRange(DataChecker.Check(check.Theme!, dataObject, Path.GetFileName(dataFile)));
        }

        RenderResult rendered;
        try
        {
            rendered = await renderer.RenderAsync(layout, resolution.Site with { Url = url }, dataObject, key, cancellationToken);
        }
        catch (RenderNotFoundException ex)
        {
            throw new McpException($"{ex.Message} Layouts: {string.Join(", ", check.Theme!.Layouts.Keys)}.");
        }

        problems.AddRange(rendered.Problems);
        return Result(rendered.Html);

        RenderLayoutResult Result(string? html) => new(html, problems.Select(ToolProblem.From).ToList());
    }

    public ExplainProblemResult ExplainProblem(
        [Description("A problem code, e.g. template.unsafe_url.")] string code)
    {
        var explanation = FormatSpec.Explain(code)
            ?? throw new McpException($"\"{code}\" is not a problem code. Codes: {string.Join(", ", FormatSpec.Codes())}.");
        return new ExplainProblemResult(
            explanation.Code,
            explanation.Category,
            explanation.Severity == ProblemSeverity.Warning ? "warning" : "error",
            explanation.RaisedWhen,
            explanation.Path);
    }

    public string DescribeFormat() => FormatSpec.Text;

    public ScaffoldComponentResult ScaffoldComponent(
        [Description("The component name, e.g. promo-banner: lowercase letters and digits in parts joined by hyphens.")] string name,
        [Description("Variant names; the first is the default. Default: [\"default\"].")] string[]? variants = null)
    {
        if (folder.Package is not null)
        {
            throw new McpException("This server was started with a theme package, which is read-only: start it with the theme folder to add components.");
        }

        IReadOnlyList<ScaffoldFile> files;
        try
        {
            files = ComponentScaffold.Files(name, variants);
        }
        catch (ArgumentException ex)
        {
            throw new McpException(ex.Message.Split(" (Parameter", 2)[0]);
        }

        var componentFolder = folder.Resolve($"components/{name}", "component");
        if (Directory.Exists(componentFolder) || File.Exists(componentFolder))
        {
            throw new McpException($"components/{name} already exists; scaffold_component never overwrites.");
        }

        var targets = files.Select(file => (Path: folder.Resolve(file.Path, "component file"), file.Content)).ToList();
        Directory.CreateDirectory(componentFolder);
        foreach (var (path, content) in targets)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            stream.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content));
        }

        return new ScaffoldComponentResult(files.Select(file => file.Path).ToList());
    }

    public ScaffoldSchemaResult ScaffoldSchema(
        [Description("The data list, as layouts name it in data.source, e.g. properties.")] string list,
        [Description("The sample data file to infer from, relative to the theme folder, e.g. data.json or dev/data.json.")] string sample)
    {
        if (folder.Package is not null)
        {
            throw new McpException("This server was started with a theme package, which is read-only: start it with the theme folder to add data schemas.");
        }

        if (!DataSchemaScaffold.IsValidListName(list))
        {
            throw new McpException($"\"{list}\" can't be scaffolded: use letters, digits, _ and -, starting with a letter or digit, at most {DataSchemaScaffold.MaxNameLength} characters.");
        }

        // Resolve both paths before reading anything, so a refused path never half-runs.
        var dataFile = InputFile(sample, DataLoader.DefaultFileName, "sample")!;
        var schemaPath = $"{DataSchemaFile.Folder}/{list}{DataSchemaFile.Suffix}";
        var target = folder.Resolve(schemaPath, "data schema");
        if (File.Exists(target) || Directory.Exists(target))
        {
            throw new McpException($"{schemaPath} already exists; scaffold_schema never overwrites.");
        }

        var loaded = DataLoader.Load(dataFile);
        if (loaded.Data is null)
        {
            throw new McpException($"The sample data can't be read: {string.Join(" ", loaded.Problems)}");
        }

        DataSchemaScaffoldResult scaffold;
        try
        {
            scaffold = DataSchemaScaffold.Infer(list, loaded.Data);
        }
        catch (ArgumentException ex)
        {
            throw new McpException(ex.Message.Split(" (Parameter", 2)[0]);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        using (var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
        {
            stream.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(scaffold.File.Content));
        }

        return new ScaffoldSchemaResult(scaffold.File.Path, scaffold.Notes);
    }

    /// <summary>An explicit file must exist inside the theme folder; the default is used only when it exists.</summary>
    private string? InputFile(string? relativePath, string defaultName, string what)
    {
        if (relativePath is not null)
        {
            var path = folder.Resolve(relativePath, what);
            return File.Exists(path) ? path : throw new McpException($"{what} file not found: {relativePath}");
        }

        // A package's folder is not a theme folder: its site.json, if any, isn't the theme's, so nothing is read by default.
        if (folder.Package is not null)
        {
            return null;
        }

        var fallback = Path.Combine(folder.Root, defaultName);
        return File.Exists(fallback) ? folder.Resolve(defaultName, what) : null;
    }
}
