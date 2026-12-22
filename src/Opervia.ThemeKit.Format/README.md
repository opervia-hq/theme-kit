# Opervia.ThemeKit.Format

The theme format of the [Opervia Theme Kit](https://github.com/opervia-hq/theme-kit), version 1, without a template engine: load site values
(`SiteLoader`) and data (`DataLoader`), and resolve one site's tokens, brand and sections against a theme
(`SiteResolver.Resolve`). For a host that serves a theme: the dev server's routes (`ThemeRoutes.Match`), the pages a theme serves for given data
(`ThemePages.List`) and checking data against the theme's data schemas (`DataChecker.Check`). Every problem is a `Problem` with a path, a stable code from `ProblemCodes` and a severity.

To check and render a theme, use [Opervia.ThemeKit.Rendering](https://www.nuget.org/packages/Opervia.ThemeKit.Rendering),
which depends on this package.

**Version 1.x:** the library follows semantic versioning: across 1.x its public API is only added to. The theme format
itself is frozen at version 1, and the `opervia-theme` CLI and MCP server are stable across 1.x.

- [Theme format specification](https://github.com/opervia-hq/theme-kit/blob/main/spec/theme-format.md)
- Licence: MIT OR Apache-2.0