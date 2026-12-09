using ModelContextProtocol.Server;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Mcp;

// opervia-theme-mcp <theme>: a local MCP server on stdio for one theme folder or package (AGENTS.md §8, slice 10).
// Standard output carries the protocol only; anything for people goes to standard error.
const string Usage = """
    usage: opervia-theme-mcp <theme-folder | package.optheme>

    A local MCP server (stdio) for one theme folder. Tools: validate_theme, render_layout,
    explain_problem, describe_format, scaffold_component, scaffold_schema. Every path stays inside the folder.
    Given a .optheme package, the theme is read-only and checked exactly as packaged.
    """;

switch (args)
{
    case ["help" or "--help" or "-h"]:
        Console.Error.WriteLine(Usage);
        return 0;
    case [var theme] when !theme.StartsWith('-'):
        if (!Directory.Exists(theme) && !(ThemePackage.IsPackagePath(theme) && File.Exists(theme)))
        {
            Console.Error.WriteLine(ThemePackage.IsPackagePath(theme)
                ? $"opervia-theme-mcp: theme package not found: {theme}"
                : $"opervia-theme-mcp: theme folder not found: {theme}");
            return 2;
        }

        var options = ThemeServer.CreateOptions(new ThemeFolder(theme));
        await using (var transport = new StdioServerTransport(options))
        await using (var server = McpServer.Create(transport, options))
        {
            await server.RunAsync();
        }

        return 0;
    default:
        Console.Error.WriteLine(Usage);
        return 2;
}
