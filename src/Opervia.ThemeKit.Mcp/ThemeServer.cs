using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Opervia.ThemeKit.Mcp;

/// <summary>The server's identity and its six tools, bound to one <see cref="ThemeFolder"/>.</summary>
internal static class ThemeServer
{
    public const string Name = "opervia-theme";

    public static McpServerOptions CreateOptions(ThemeFolder folder)
    {
        var tools = new ThemeTools(folder);
        var collection = new McpServerPrimitiveCollection<McpServerTool>();
        collection.Add(Tool(
            (Func<ValidateThemeResult>)tools.ValidateTheme,
            "validate_theme",
            "Validate the theme: read its files, check theme.json and the component schemas, and compile every template. Returns every problem (path, code, severity, message). The theme is valid when there are no errors; warnings are allowed.",
            readOnly: true));
        collection.Add(Tool(
            tools.RenderLayoutAsync,
            "render_layout",
            "Render one layout to HTML with the site values and data, as `opervia-theme render` does. Returns the HTML and every problem; HTML is null when a problem stopped the render. Site value problems are reported but the page still renders with the theme's values. Pass url to set site.url.",
            readOnly: true));
        collection.Add(Tool(
            (Func<string, ExplainProblemResult>)tools.ExplainProblem,
            "explain_problem",
            "Explain a problem code from the format specification: when it is raised, whether it is an error or a warning, and what its path points at.",
            readOnly: true));
        collection.Add(Tool(
            (Func<string>)tools.DescribeFormat,
            "describe_format",
            "The theme format specification (Markdown): the package layout, theme.json, component schemas, layouts, site and data files, tags, filters, safety rules, limits and every problem code.",
            readOnly: true));
        collection.Add(Tool(
            (Func<string, string[]?, ScaffoldComponentResult>)tools.ScaffoldComponent,
            "scaffold_component",
            "Create a new component: components/<name>/<name>.liquid and <name>.schema.json, with a headline and a link field. Never overwrites: fails if the component folder exists. Add it to a layout with {% section \"<name>\" %}.",
            readOnly: false));
        collection.Add(Tool(
            (Func<string, string, ScaffoldSchemaResult>)tools.ScaffoldSchema,
            "scaffold_schema",
            "Create data/<list>.schema.json from the records of list in a sample data file: each field's type is inferred from its values (text, date, number, boolean, image, object, list; mixed values are text). Nothing is marked required and no key is set. Never overwrites: fails if the schema exists. Returns the path and notes on what couldn't be inferred; review the file, then add required, key, maxLength, choice, link, color and markdown by hand, and run validate_theme.",
            readOnly: false));

        return new McpServerOptions
        {
            ServerInfo = new Implementation { Name = Name, Version = Version() },
            ServerInstructions = folder.Package is { } package
                ? $"Theme tools for one Opervia theme package (read-only): {package}. validate_theme and render_layout check and render it exactly as packaged; scaffold_component and scaffold_schema are refused. site and data paths are relative to the package's folder, {folder.Root}, and are read only when given."
                : $"Theme authoring tools for one Opervia theme folder: {folder.Root}. Paths are relative to that folder; nothing outside it is read or written. Call describe_format first to learn the format, validate_theme after every change.",
            ToolCollection = collection,
        };
    }

    /// <summary>
    /// The SDK's options, but without escaping <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>, quotes and backticks as
    /// <c><</c> and so on: a tool result is read by a client (often a model) inside a JSON-RPC message, never
    /// embedded in HTML, and rendered pages would otherwise be unreadable in the text copy of the result.
    /// </summary>
    private static readonly JsonSerializerOptions ResultJson = new(McpJsonUtilities.DefaultOptions)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static McpServerTool Tool(Delegate method, string name, string description, bool readOnly) =>
        McpServerTool.Create(method, new McpServerToolCreateOptions
        {
            Name = name,
            Description = description,
            ReadOnly = readOnly,
            Destructive = false,
            Idempotent = readOnly,
            OpenWorld = false,
            UseStructuredContent = true,
            SerializerOptions = ResultJson,
        });

    private static string Version() =>
        typeof(ThemeServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
}
