# Opervia Theme Kit

![Creating a theme with init, checking it with validate, previewing it with dev, then editing site.json and refreshing the page](docs/images/demo.gif)

The Opervia Theme Kit lets you build website themes in plain HTML and [Liquid](https://shopify.github.io/liquid/),
check them and preview them on your own machine. A theme declares its design choices (colours, fonts, spacing), the
components a site can arrange and fill in, and the data each page reads. The kit validates all of that, renders pages
from local JSON files in a sandbox that treats data as untrusted, and packages a finished theme as a single `.optheme`
file. It works offline and has no account, server or database. It includes a command-line tool (`opervia-theme`), a
local MCP server for AI assistants (`opervia-theme-mcp`), the [format specification](spec/theme-format.md) and a
conformance suite.

## Install

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```text
dotnet tool install --global Opervia.ThemeKit.Cli
dotnet tool install --global Opervia.ThemeKit.Mcp     # only for the AI assistant tools
```

Update with `dotnet tool update --global Opervia.ThemeKit.Cli`.

## Quick start

```text
opervia-theme init my-theme        # a starter theme, with sample site.json and data.json
opervia-theme validate my-theme    # every problem, with its file and line
opervia-theme dev my-theme         # preview at http://localhost:5555/
opervia-theme package my-theme     # check it, then write starter-0.1.0.optheme
```

`dev` re-reads the theme on every request, so an edit shows when you refresh. Open `/` for the `home` layout and
`/vehicle/2024-example-suv` for one record. `render` writes one page to a file instead:

```text
opervia-theme render my-theme --layout home --site my-theme/site.json --data my-theme/data.json --out home.html
```

Problems are printed one per line:

```text
components/hero/hero.liquid:4: template.unsafe_url: warning: href="{{ fields.cta_link }}" lets data choose the URL's scheme, e.g. javascript:. End the output with | safe_url.
```

Exit codes: `0` no errors (warnings allowed), `1` errors, `2` usage error. `opervia-theme help` lists every option.

## What a theme is

```text
my-theme/
├── theme.json                         tokens (colours, fonts, lengths, choices) and brand slots
├── layouts/home.liquid                one per page type; JSON front matter names the data it reads
├── components/hero/hero.liquid        placed with {% section "hero" %}
├── components/hero/hero.schema.json   its variants and fields, which a site fills in
├── snippets/card.liquid               partials for {% render "card" %}
├── data/inventory.schema.json         what one record of the inventory list holds
└── assets/theme.css                   styles that use the tokens as CSS variables
```

A site picks token values, brand values (logo, name, tagline) and each section's variant and fields in `site.json`;
anything it leaves out falls back to the theme's defaults. The [specification](spec/theme-format.md) defines every key,
tag, filter and problem code.

The [`automobile`](https://github.com/opervia-hq/themes/tree/main/automobile) example theme, with one of its three sample brands:

![Home page of the automobile theme with the Example Motors brand: header, hero, search panel and vehicle grid](docs/images/automobile.png)

## Data

A theme says what data it reads; the kit never fetches it. Each layout names one list in its front matter
(`{ "data": { "source": "inventory", "mode": "list" } }`), and a data file is a JSON object of such lists
(`{ "inventory": [ { "slug": "2024-example-suv", "price": 32990 } ] }`). Locally that file is `data.json`, or
`dev/data.json`, or `--data`. Any host that renders the theme supplies data in the same shape.

`data/<list>.schema.json` is the contract for a list. It gives each field's type (`text`, `number`, `date`, `image`,
`object`, `list` and more), says which fields are required, and names the key that finds one record. For
`data/inventory.schema.json`:

```json
{
  "name": "inventory",
  "key": "slug",
  "fields": {
    "slug":  { "type": "text", "required": true },
    "price": { "type": "number" },
    "photo": { "type": "image" }
  }
}
```

Schemas never change what renders. They are checks:
- `validate`, `render` and `dev` warn when sample data doesn't fit the schema, and when a template reads a field the schema doesn't declare.
- `package` refuses a theme that reads a list without a schema, or a field the schema doesn't declare.

To start a schema from real data, ask the MCP tool `scaffold_schema` (below), which infers one from a sample file.
See [Data schemas](spec/theme-format.md#data-schemas).

Data is untrusted wherever it comes from. Every value is HTML-encoded on output. URLs pass through `safe_url`, which
refuses `javascript:` and other unsafe schemes. Every render is limited in time, steps, recursion and output size, so
a bad template or bad data fails with a problem instead of hanging.

## With an AI assistant (MCP)

`opervia-theme-mcp <theme-folder>` gives an assistant six tools for that one folder: `validate_theme`,
`render_layout`, `explain_problem`, `describe_format`, `scaffold_component` and `scaffold_schema`. It speaks MCP over
stdio. It reads and writes only inside the folder, and uses no network and runs no commands. See
[MCP server](spec/theme-format.md#mcp-server).

**Claude Desktop**: Settings → Developer → Edit Config opens `claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "opervia-theme": {
      "command": "opervia-theme-mcp",
      "args": ["/full/path/to/my-theme"]
    }
  }
}
```

Restart Claude Desktop after saving. If it can't find the command, give its full path: `dotnet tool install` puts it in
`~/.dotnet/tools/` (on Windows, `%USERPROFILE%\.dotnet\tools\opervia-theme-mcp.exe`).

**VS Code**: `.vscode/mcp.json` in your workspace:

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

**Claude Code**:

```text
claude mcp add opervia-theme -- opervia-theme-mcp /full/path/to/my-theme
```

Then ask, for example: "Validate the theme and fix any problems", "Add a promo banner component to the home page", or
"Write a data schema for the inventory list from dev/data.json".

## Stability

- **Theme format version 1 is frozen.** A theme that is valid today stays valid and renders the same in every release
  of version 1. New versions may add warnings, which never change an exit code, but never new errors for a valid
  theme. Problem codes are stable.
- **`opervia-theme` and `opervia-theme-mcp` follow semantic versioning from 1.0.** Across 1.x, commands, options,
  exit codes, the problem line format, and MCP tool names and arguments stay compatible; new ones may be added.
- **The libraries `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` follow semantic versioning from 1.0.**
  Their API is small (`ThemeCheck`, `SiteLoader`, `SiteResolver`, `DataLoader`, `ThemeRenderer` and their results, plus
  `ThemeRoutes`, `ThemePages` and `DataChecker` for hosts that serve a theme). Across 1.x nothing in it is removed or
  changed; new members may be added ([decision 0009](docs/decisions/0009-libraries-1-0.md)).

See [CHANGELOG.md](CHANGELOG.md) for what each release changed.

## More

- [Theme format specification](spec/theme-format.md), including the [conformance suite](spec/theme-format.md#conformance)
  that any renderer for the format must pass.
- [Example themes](https://github.com/opervia-hq/themes): complete themes with sample brands and data, and the tools
  that check them.
- [Design decisions](docs/decisions/) and [open questions](docs/open-questions.md).
- [Contributing](CONTRIBUTING.md) and [security](SECURITY.md).

## Building from source

```text
dotnet build -warnaserror
dotnet test
pwsh build/smoke-test.ps1
```

The tests include the conformance suite in `spec/conformance/`. The smoke test packs the packages, installs both tools
from them and uses them as a newcomer would. See [CONTRIBUTING.md](CONTRIBUTING.md).

## Licence

Dual-licensed under either of [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE), at your option.

Unless you state otherwise, any contribution you submit for inclusion is dual-licensed as above, without additional
terms or conditions.
