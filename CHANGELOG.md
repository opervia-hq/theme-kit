# Changelog

All notable changes to the Opervia Theme Kit. The tools (`opervia-theme`, `opervia-theme-mcp`) and, from 1.0.0, the
libraries `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` follow [semantic versioning](https://semver.org).
The theme format is versioned separately and is at version 1. See [RELEASING.md](RELEASING.md).

## [Unreleased]

## [1.0.4] - 2026-12-22

`opervia-theme` and `opervia-theme-mcp` 1.0.4, `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` 1.0.0. The
theme format is unchanged.

### Libraries

- `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` are 1.0.0, with the same API as 0.4.0. From here they
  follow semantic versioning: across 1.x their public API is only added to, and a breaking change waits for 2.0
  (decision 0009). Security fixes go to the latest 1.x release.

## [1.0.3] - 2026-12-22

`opervia-theme` and `opervia-theme-mcp` 1.0.3, `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` 0.4.0. The
theme format is unchanged.

### Libraries

- `ThemePage.Source`: the data list the page's layout reads (its `data.source`), null for a layout without data. For a
  record page, `RecordIndex` counts in that list. Hosts no longer need to work it out by listing the pages one list at a
  time (decision 0008). Additions only.

## [1.0.2] - 2026-12-17

`opervia-theme` and `opervia-theme-mcp` 1.0.2, `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` 0.3.0. The
theme format is unchanged.

### Libraries

- `ThemePages.List` (`ThemePage`): every page a theme serves for given data, with its layout, its key, its URL path
  (percent-encoded, as `ThemeRoutes.Match` decodes it) and, for a record page, the index of the record it shows
  (decision 0008). Additions only.
- The `Opervia.ThemeKit.Rendering` README's host examples check `check.Theme` and `check.Renderer` for null and print `check.Problems` before using them, instead of `check.Theme!`.
- `ThemeCheckResult.FindAsset` on a theme folder (and so the dev server) opens an asset once, checks the opened file's real path (inside `assets/`, no link on the way) and reads from that same handle, so a link swapped in after the check can't be read.

### Fixed

- Data text that isn't valid Unicode, such as an escaped lone surrogate (`"model": "\ud800"`), no longer crashes
  anything. System.Text.Json parses it but throws `InvalidOperationException` when it is read as a string. Before:
  - On a theme with a data schema, `DataChecker.Check` threw on it in any text field of a checked list, the key or
    not. So `validate --data` and `render` stopped with an unhandled exception, even for a record that was fine;
    `dev` answered 500 ("The dev server failed: …") for every page; and `render_layout` returned only the MCP
    server's "An error occurred invoking 'render_layout'".
  - In a record key, `ThemeRenderer.RenderAsync` threw for every key looked up after that record in the list.

  Now `DataChecker` reports it as a `data.invalid_field_type` warning, "Must be text, found text that isn't valid
  Unicode (a lone surrogate).", and such a key matches nothing, like `null`. Records that are fine render. A page that
  outputs the bad value, the key included, still fails with `render.error` (open question 83).

## [1.0.1] - 2026-12-11

`opervia-theme` and `opervia-theme-mcp` 1.0.1, `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` 0.2.0. The
theme format is unchanged.

### Libraries

A public API for hosts that serve a theme (decision 0007). Additions only:

- `ThemeCheck.Run(Stream, string, RenderLimits?)` checks a `.optheme` package held in memory, exactly as a package file is checked.
- `ThemeCheckResult.Package` (`ThemePackageInfo`): what an accepted package's `package.json` says: name, version, format version and the tool that wrote it.
- `ThemeCheckResult.FindAsset` (`ThemeAsset`): a file from the theme's `assets/` folder, with the dev server's path rules and content types.
- `ThemeRoutes.Match` (`ThemeRequest`, `ThemeRequestKind`): the dev server's routes, `/`, `/<layout>`, `/<layout>/<key>` and `/assets/<path>`, for any host.
- `DataChecker.Check`: checks data against the theme's data schemas.

### CLI (`opervia-theme`)

- The dev server uses the shared routes and asset lookup; it answers exactly as before.
- Fixed the usage error for more than one theme folder: "takes only a theme folder", not "takes one a theme folder".

## [1.0.0] - 2026-12-09

The first public release: theme format version 1, frozen from this release, with `opervia-theme` 1.0.0,
`opervia-theme-mcp` 1.0.0, and `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` 0.1.0. Requires .NET 10.

- Package icon.

### Format (version 1)

- **Theme package:** `theme.json`, `layouts/`, `components/<name>/` (a template and a schema), `snippets/`, `data/` and `assets/`. All JSON is strict: no comments, no trailing commas, no duplicate keys. Unknown properties are warnings.
- **`theme.json`:**
  - Tokens of type `color`, `length`, `font` and `choice`, written as CSS custom properties (`color.primary` → `--color-primary`).
  - Font options can be self-hosted, with `@font-face` rules for the chosen font.
  - Brand slots the site fills in (a logo, a name, a tagline), theme-wide section `defaults`, and `guardrails` (accepted, not checked yet).
- **Component schemas:**
  - Variants: the first is the default.
  - Fields of type `text`, `richtext`, `number`, `boolean`, `choice`, `link`, `image`, `color`, and `list` (with `item` and `maxItems`).
- **Layouts:**
  - JSON front matter declares the data a layout reads: `list` mode (`records`, capped at `pageSize`) or `record` mode (`record`, found by `data.key`).
  - Record keys match by their text form, with numbers in plain form.
- **Tags:**
  - `{% section %}`, with optional placement ids and data arguments.
  - `{% theme_styles %}`.
  - `{% render %}` for snippets only. `{% include %}` is not supported, and rendering a component as a snippet is an error.
- **Filters:** `money`, `number`, `asset_url`, `safe_url`, `absolute_url` (with a host-supplied `site.url`) and `markdown`. Unknown filter names are warnings.
- **Rich text:** `richtext` fields and the `markdown` filter render a small Markdown subset.
- **Site values:** `site.json` sets tokens, brand and per-section variants and fields. Each value is resolved in order: site, then theme defaults, then the schema's default.
- **Data schemas:** `data/<list>.schema.json`.
  - Fields of type `text`, `markdown`, `number`, `boolean`, `choice`, `link`, `image`, `color`, `date`, `object` and `list`, with `required` and an optional `key`.
  - Sample data that doesn't fit, and a template that reads an undeclared field, are warnings.
- **Package file:** `.optheme`, a deterministic zip with a `package.json` manifest that lists every file's SHA-256.
- **Problems:** every problem has a path, a stable dotted code and a severity. Errors fail validation; warnings never do.
- **Conformance suite** in `spec/conformance/`: themes with the exact HTML any renderer for the format must produce, including the package and data-schema cases.

### CLI (`opervia-theme`)

- `init`: writes a starter theme with sample `site.json` and `data.json`, and never writes into a folder that isn't empty.
- `validate`: loads, validates and compiles the theme and reports every problem, plus sample-data warnings (`--data`).
- `render`: renders one layout to standard output or `--out`, with `--site`, `--data`, `--key` and `--url`.
- `dev`: serves a preview at `http://localhost:5555/`, re-reads the theme on every request, and shows problems on an error page.
- `package`: writes `<name>-<version>.optheme`. It refuses a theme with errors, a list without a data schema, or a template reading an undeclared field.
- `validate`, `render` and `dev` accept a `.optheme` package in place of a theme folder.
- Problems print one per line as `path: code: message`. Exit codes: `0` no errors, `1` errors, `2` usage error.

### MCP server (`opervia-theme-mcp`)

- A local MCP server over stdio for one theme folder or package, protocol revision 2025-11-25, built on the official MCP C# SDK.
- Tools:
  - `validate_theme` and `render_layout`;
  - `explain_problem` and `describe_format`, which serve the specification;
  - `scaffold_component`, which writes a component and its schema;
  - `scaffold_schema`, which infers a data schema from a sample file.
- `scaffold_component` and `scaffold_schema` never overwrite, and are refused for a package.

### Security

- All output is HTML-encoded: `<`, `>`, `&`, `"` and `'` are escaped.
  - Control characters other than tab, line feed and carriage return, U+FFFE, U+FFFF and lone surrogates are replaced with U+FFFD.
  - `raw` doesn't turn encoding off.
  - Rich text writes only the Markdown subset's HTML.
- An output in an unquoted attribute value is an error (`template.unquoted_attribute`).
- URLs:
  - `link` values and the `safe_url` filter allow only relative URLs and `http`, `https`, `mailto` and `tel`.
  - An output that starts an `href` or `src` without a safe filter is a warning (`template.unsafe_url`).
  - Data written into CSS is a warning (`template.data_in_style`).
  - Token values are checked against their type before `{% theme_styles %}` writes them.
- Every render is limited:
  - 200 KB per template, 20 levels of nesting, 100,000 steps;
  - 5,000,000 characters of output, 10,000 items in a list, 2 seconds.
  - A render that hits a limit fails with a problem and never hangs.
- Templates can read only the theme's own snippets and components, and render with a plain JSON model.
- The dev server:
  - answers loopback connections only;
  - refuses every path outside `assets/`, in any encoding, and refuses links;
  - answers only `GET` and `HEAD`.
- The MCP server reads and writes only inside its theme folder: absolute paths, `..`, and symbolic links or junctions are refused. It uses no network and runs no commands.
- A package is checked before anything in it is read: entry paths, size limits (so a zip bomb is refused without being expanded) and every file's hash. `package` never follows a symbolic link or junction.

[Unreleased]: https://github.com/opervia-hq/theme-kit/compare/v1.0.4...HEAD
[1.0.4]: https://github.com/opervia-hq/theme-kit/compare/v1.0.3...v1.0.4
[1.0.3]: https://github.com/opervia-hq/theme-kit/compare/v1.0.2...v1.0.3
[1.0.2]: https://github.com/opervia-hq/theme-kit/compare/v1.0.1...v1.0.2
[1.0.1]: https://github.com/opervia-hq/theme-kit/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/opervia-hq/theme-kit/releases/tag/v1.0.0
