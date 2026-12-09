# opervia-theme-mcp

A local [MCP](https://modelcontextprotocol.io) server from the [Opervia Theme Kit](https://github.com/opervia-hq/theme-kit). It gives an AI assistant
six tools for one theme folder: `validate_theme`, `render_layout`, `explain_problem`, `describe_format`,
`scaffold_component` and `scaffold_schema`. It speaks stdio, reads and writes only inside that folder, uses no network
and runs no commands.

```text
dotnet tool install --global Opervia.ThemeKit.Mcp
opervia-theme-mcp /full/path/to/my-theme
```

Configure it in your assistant as a stdio server whose command is `opervia-theme-mcp` and whose one argument is the
theme folder. See the [README](https://github.com/opervia-hq/theme-kit#with-an-ai-assistant-mcp) for Claude Desktop, Claude Code and VS Code.

Requires the .NET 10 runtime. Tool names and their inputs are stable across 1.x.

- [MCP server in the specification](https://github.com/opervia-hq/theme-kit/blob/main/spec/theme-format.md#mcp-server)
- Licence: MIT OR Apache-2.0