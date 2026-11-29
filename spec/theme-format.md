# Opervia theme format, version 1

> **Status: draft.** This file currently documents how themes are read and validated, and every problem code. The full package, tag, filter and data reference is completed in a later release.

## Reading a theme

A theme is a folder containing `theme.json`, `layouts/`, `components/`, and optionally `snippets/` and `assets/`.

### JSON files

`theme.json`, component schemas (`components/<name>/<name>.schema.json`) and layout front matter are strict JSON:

- Comments, trailing commas and duplicate property names are errors.
- Property names are case-sensitive (`formatVersion`, not `FormatVersion`).
- Unknown properties are ignored, so a theme written for a newer format still loads in an older tool.
- A value of the wrong type (for example `"pageSize": "ten"` or `"tokens": []`) is reported as invalid JSON.

### Layout front matter

Front matter is optional. It starts when the first line of the layout is `---` and ends at the next line that is `---`. Trailing spaces on those lines, and both LF and CRLF line endings, are accepted. Everything after the closing line is the Liquid template. A `---` line anywhere else in a layout without front matter is ordinary template text.

If present, `data` must have:

| Key | Rule |
|---|---|
| `source` | Required, non-empty. The name of a collection in the data file. |
| `mode` | Required: `list` (exposes `records`) or `record` (exposes `record`). |
| `key` | Required when `mode` is `record`; the record property to look up by, e.g. `slug`. |
| `pageSize` | Optional; at least 1. |

### Token values

| Type | Accepted values |
|---|---|
| `color` | `#rgb`, `#rrggbb` or `#rrggbbaa` (hex digits, either case) |
| `length` | A non-negative number followed by `px`, `rem`, `em` or `%`, e.g. `8px`, `1.5rem`. `0` needs a unit. |
| `font` | Letters, digits, spaces, commas, hyphens and underscores, e.g. `Open Sans`. If `options` is given, the value must be one of them. |
| `choice` | Same characters as `font`, and must be one of `options`. |

Token names use lowercase letters and digits in parts separated by single dots or hyphens (`color.primary`, `space-2`). Every token needs a `default`.

Token values are written into a `<style>` element, so these rules are allow-lists: anything else is rejected rather than escaped.

## Problems

Every problem has a **path**, a **code** and a **message**.

- **Path** is relative to the theme root and uses forward slashes. When the line is known it ends in `:line` (1-based), for example `theme.json:4` or `layouts/home.liquid:6`. Line numbers in front matter count from the top of the layout file.
- **Code** is stable: tools and scripts may depend on it. Messages may change.
- All problems are errors. A theme is valid when there are none.

The CLI prints one problem per line and exits `0` (valid), `1` (problems) or `2` (usage error).

### Theme

| Code | Raised when | Path |
|---|---|---|
| `theme.missing_manifest` | There is no `theme.json` at the theme root. Nothing else in the theme is checked. | `theme.json` |
| `theme.invalid_json` | `theme.json` or a component schema cannot be read as JSON (see [JSON files](#json-files)). Nothing else in that file is checked. | the file, with line |
| `theme.missing_property` | `name` or `version` is missing or blank. | `theme.json` |
| `theme.unsupported_format_version` | `formatVersion` is missing or is not `1`. | `theme.json` |
| `theme.missing_layouts` | `layouts/` has no `.liquid` files. Not raised when a layout exists but its front matter is unreadable. | `layouts` |

### Tokens

| Code | Raised when | Path |
|---|---|---|
| `token.invalid_name` | A token name breaks the [naming rule](#token-values). | `theme.json` |
| `token.invalid_type` | `type` is missing or is not `color`, `length`, `font` or `choice`. The token's other checks are skipped. | `theme.json` |
| `token.missing_default` | A token has no `default`. | `theme.json` |
| `token.default_not_in_options` | A `choice` token's default is not in `options` (or it has no `options`), or a `font` token with `options` has a default not among them. | `theme.json` |
| `token.invalid_default` | The default is not a valid value for the token's type (see [Token values](#token-values)). | `theme.json` |
| `token.invalid_option` | An entry in a `font` or `choice` token's `options` uses characters outside the allowed set. | `theme.json` |

### Theme defaults

| Code | Raised when | Path |
|---|---|---|
| `defaults.unknown_section` | `defaults` names a component that does not exist. | `theme.json` |
| `defaults.unknown_variant` | `defaults.<section>.variant` is not one of that component's variants. | `theme.json` |

### Components

| Code | Raised when | Path |
|---|---|---|
| `component.missing_template` | `components/<name>/` has no `<name>.liquid`. | `components/<name>/<name>.liquid` |
| `component.missing_schema` | `components/<name>/` has no `<name>.schema.json`. | `components/<name>/<name>.schema.json` |
| `component.name_mismatch` | The schema's `name` is not the folder name. | the schema |
| `component.missing_variants` | `variants` is missing or empty. | the schema |
| `component.duplicate_variant` | A variant is listed more than once (raised once per extra copy). | the schema |
| `component.invalid_field_type` | A field's `type` is missing or is not `text`, `richtext`, `number`, `boolean`, `choice`, `link`, `image` or `color`. | the schema |
| `component.missing_options` | A `choice` field has no `options`, or an empty list. | the schema |

### Layouts and templates

| Code | Raised when | Path |
|---|---|---|
| `layout.invalid_front_matter` | Front matter has no closing `---`, is not valid JSON, or breaks a [`data` rule](#layout-front-matter). A layout whose front matter cannot be read is left out of the theme. | the layout, with line when known |
| `layout.unknown_section` | A layout uses `{% section "name" %}` and there is no component `name`. | the layout, with line |
| `template.parse_error` | A layout, component or snippet is not valid Liquid. *Not yet raised: checked by the renderer, coming next.* | the template, with line |

### Site values

These check a site's values (`site.json`) against the theme. *Not yet raised: checked by site resolution, coming next.*

| Code | Raised when | Path |
|---|---|---|
| `site.invalid_token_value` | A site token value is not valid for the token's type or options. | `site.json` |
| `site.unknown_section` | `sections` names a component that does not exist. | `site.json` |
