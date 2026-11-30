using ModelContextProtocol.Server;
using Opervia.ThemeKit.Mcp;

// opervia-theme-mcp <theme-folder>: a local MCP server on stdio for one theme folder (AGENTS.md §8, slice 10).
// Standard output carries the protocol only; anything for people goes to standard error.
const string Usage = """
    usage: opervia-theme-mcp <theme-folder>

    A local MCP server (stdio) for one theme folder. Tools: validate_theme, render_layout,
    explain_problem, describe_format, scaffold_component. Every path stays inside the folder.
    """;

switch (args)
{
    case ["help" or "--help" or "-h"]:
        Console.Error.WriteLine(Usage);
        return 0;
    case [var theme] when !theme.StartsWith('-'):
        if (!Directory.Exists(theme))
        {
            Console.Error.WriteLine($"opervia-theme-mcp: theme folder not found: {theme}");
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
