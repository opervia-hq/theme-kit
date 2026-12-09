# Security

The Theme Kit renders templates against data that usually comes from somewhere the theme author doesn't control. The
renderer treats that data as untrusted, and its sandbox rules are listed under [Security in the
changelog](CHANGELOG.md#security) and specified in [the format specification](spec/theme-format.md#output-and-limits).
We take any way around them seriously, for example:

- data that renders as markup or script instead of text;
- a URL from data or site values that gets past `safe_url` or the `link` check with an unsafe scheme;
- a template or data that hangs a render, or uses unbounded memory, despite the limits;
- a template that reads files outside its theme;
- the dev server serving a file outside the theme's `assets/` folder, or answering another machine;
- the MCP server reading or writing outside its theme folder;
- a `.optheme` package that writes, reads or expands beyond its checks.

## Reporting a vulnerability

**Please report privately. Don't open a public issue or pull request.**

Use GitHub's private vulnerability reporting: on this repository, open **Security → Report a vulnerability**, or go to
<https://github.com/opervia-hq/theme-kit/security/advisories/new>. Include the version, a minimal theme, site or data
file that shows the problem, and what you expected instead.

We aim to acknowledge a report within 5 working days and to keep you informed until it is fixed. Once a fix is released,
we publish a GitHub security advisory and credit you, unless you'd rather not be named.

## Supported versions

| Package | Supported with security fixes |
|---|---|
| `opervia-theme` and `opervia-theme-mcp` | The latest 1.x release |
| `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` | The latest 0.x release |

Fixes are released as new versions. Update with `dotnet tool update --global Opervia.ThemeKit.Cli` (and `.Mcp`).
