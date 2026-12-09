# Opervia Theme Kit

Build website themes in plain HTML and Liquid, preview them locally against your own API, and run them on Opervia at any scale.

> **Status:** format version 1 is frozen: a theme valid today stays valid and renders the same in every release of version 1. The packages are not published yet.

## What's here

- **[Theme format specification](spec/theme-format.md)**: the `theme.json` design contract, component schemas, layouts, the tags and filters templates can use, and every problem code.
- **Renderer**: sandboxed Liquid rendering for one site at a time. Data is treated as untrusted: output is always HTML-encoded, unsafe URLs are refused, and every render has limits on time, work and size.
- **CLI** (`opervia-theme`): `init`, `validate`, `render` and `dev`, a local preview server that reads JSON files.
- **MCP server** (`opervia-theme-mcp`): the same checks and rendering as tools for an AI assistant, for one theme folder, over stdio.
- **[Conformance suite](spec/theme-format.md#conformance)**: example themes with the exact HTML they must render to. Any renderer for the format must pass them.

## Usage

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). The CLI isn't published yet, so install it from this repository:

```text
dotnet pack src/Opervia.ThemeKit.Cli -c Release -o ./artifacts
dotnet tool install --global Opervia.ThemeKit.Cli --add-source ./artifacts
```

For the MCP server, also:

```text
dotnet pack src/Opervia.ThemeKit.Mcp -c Release -o ./artifacts
dotnet tool install --global Opervia.ThemeKit.Mcp --add-source ./artifacts
```

Create a theme, check it and preview it:

```text
opervia-theme init my-theme
opervia-theme validate my-theme
opervia-theme dev my-theme
```

`init` writes a starter theme with sample `site.json` and `data.json` files. `dev` serves it at <http://localhost:5555/> and re-reads the theme on every request, so an edit shows when you refresh. Open `/` for the `home` layout, `/vehicle/2024-example-suv` for one record, and `/assets/...` for assets.

Render a page to a file instead:

```text
opervia-theme render my-theme --layout home --site my-theme/site.json --data my-theme/data.json --out home.html
opervia-theme render my-theme --layout vehicle --key 2024-example-suv --site my-theme/site.json --data my-theme/data.json
```

Problems are printed one per line, with the file and line they refer to:

```text
components/hero/hero.liquid:4: template.unsafe_url: warning: href="{{ fields.cta_link }}" lets data choose the URL's scheme, e.g. javascript:. End the output with | safe_url.
```

| Exit code | Meaning |
|---|---|
| `0` | No errors (there may be warnings) |
| `1` | Errors |
| `2` | Usage error, e.g. an unknown option or a missing file |

`opervia-theme help` lists every option. The [specification](spec/theme-format.md) explains the theme format, the site and data files, and each problem code.

### With an AI assistant (MCP)

`opervia-theme-mcp <theme-folder>` gives an assistant six tools for that one folder: `validate_theme`, `render_layout`, `explain_problem`, `describe_format`, `scaffold_component` and `scaffold_schema`. It reads and writes only inside the folder, uses no network and runs no commands. See [MCP server](spec/theme-format.md#mcp-server).

VS Code (`.vscode/mcp.json` in your workspace):

```json
{
  "servers": {
    "opervia-theme": {
      "type": "stdio",
      "command": "opervia-theme-mcp",
      "args": ["${workspaceFolder}/my-theme"]
    }
  }
}
```

Claude Code:

```text
claude mcp add opervia-theme -- opervia-theme-mcp /full/path/to/my-theme
```

Then ask, for example: "Validate the theme and fix any problems", or "Add a promo banner component to the home page".

## Building from source

```text
dotnet build
dotnet test
```

The tests include the conformance suite in `spec/conformance/`.

## Licence

Dual-licensed under either of [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE), at your option.

Unless you state otherwise, any contribution you submit for inclusion is dual-licensed as above, without additional terms or conditions.
