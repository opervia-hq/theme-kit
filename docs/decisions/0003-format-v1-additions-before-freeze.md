# 0003: Format v1 additions before the freeze

- **Status:** accepted
- **Date:** 2026-12-05

## Context

Building the first real theme (`automobile`, in the themes repository) exposed gaps in format v1 (`themes/docs/format-requests.md`).
A format change after the freeze needs a new `formatVersion`, so every gap that changes what existing
syntax means, or how components are designed, is settled now. Five are added to v1; two are checker fixes; the rest wait.

## Decision

### 1. `richtext` is a Markdown subset

- A `richtext` field value is Markdown, rendered to HTML by the renderer. Only this subset is produced:
  paragraphs (blank line), line break (single newline → `<br>`), `**strong**`, `*em*`, `[text](url)`,
  unordered (`- `) and ordered (`1. `) lists, one level.
- Everything else is output as escaped text: raw HTML, headings, images, code, tables, nested lists.
- Every link URL goes through the same rule as `safe_url`. A refused URL renders as its link text only, no `<a>`.
- `{{ fields.x }}` for a `richtext` field writes the rendered HTML (not encoded again). `text` fields are unchanged.
- New filter `markdown`: renders any value with the same subset, for data such as `record.description`. Data stays untrusted;
  the subset is the safety boundary.
- Implementation uses a mature Markdown library (e.g. Markdig) with HTML disabled and extensions off, plus an allow-list
  check on the output. The allow-list is tested with hostile input (script, event attributes, `javascript:` links, entity tricks).

### 2. Sections take an instance id and data arguments

- Syntax: `{% section "name" %}`, `{% section "name", id: "home-latest" %}`, `{% section "name", vehicle: v %}`,
  or both. Argument values are evaluated in the caller's scope, so loop variables and `assign`ed values can be passed.
- **`id`** names a placement. Same rules as component names (lowercase letters and digits joined by hyphens). An id may be
  reused on several layouts to share settings. An id must not equal any component name.
- **Resolution** per field, and for the variant: site `sections.<id>` → site `sections.<name>` → theme `defaults.<id>` →
  theme `defaults.<name>` → schema default (first variant). Without an id, as today.
- **Data arguments** appear in the component template by their name. Reserved names, an error if passed:
  `id`, `fields`, `variant`, `site`, `records`, `record`.
- `sections` and `defaults` keys may be component names or ids found in any template. Unknown keys stay
  `site.unknown_section` / `defaults.unknown_section`.
- New problem codes:
  - `layout.invalid_section_id`: an id breaks the naming rule or equals a component name. Error, path is the template with line.
  - `layout.reserved_section_argument`: a reserved name is passed. Error, path is the template with line.

### 3. `list` field type, one level

```json
"nav": {
  "type": "list",
  "maxItems": 8,
  "item": { "label": { "type": "text", "maxLength": 24 }, "link": { "type": "link" } },
  "default": [ { "label": "Inventory", "link": "/listing" } ]
}
```

- `item` is required: field definitions using any type except `list`. `maxItems` is optional, at least 1;
  without it the general 10,000-item limit applies. Templates loop `{% for item in fields.nav %}`.
- A site value must be an array of objects. Link fields inside items follow the `link` rule. Items beyond `maxItems` are dropped.
- New problem codes:
  - `component.missing_item`: a `list` field has no `item`, or `item` is empty. Error, path is the schema.
  - `component.nested_list`: an `item` field is itself a `list`. Error, path is the schema.
  - `site.invalid_list`: a site value for a `list` field is not an array of objects. The theme's value is used. Path is the site file.
  - `site.list_too_long`: more items than `maxItems`. Warning, extra items dropped. Path is the site file.
  - Link problems inside items are `site.invalid_link`, with the item index in the message (`sections.site-header.fields.nav[2].link`).

### 4. `site.url` is supplied by the host

- Templates read `site.url`: the site's origin, e.g. `https://www.example-motors.com`, no trailing slash, no path.
  It is never read from `site.json`.
- New filter `absolute_url`: a path starting with `/` becomes `site.url` + path; an already absolute safe URL is unchanged;
  an unsafe URL becomes `""`. With no `site.url`, paths are returned unchanged.
- Where it comes from: the host that serves the site (its domain); CLI `render --url <origin>` (otherwise none); `dev` uses its own
  `http://localhost:<port>`; MCP `render_layout` takes an optional `url`. A host value that isn't an `http`/`https` origin is
  `render.error`.

### 5. Fonts are self-hosted, per option

- A `font` token's `options` may be strings, as today, or objects:

```json
{ "name": "Oswald", "fallback": "sans-serif",
  "files": [ { "path": "fonts/oswald-700.woff2", "weight": 700, "style": "normal" } ] }
```

- `fallback` is `serif`, `sans-serif` or `monospace` (default `sans-serif`). `files` are `.woff2` paths inside `assets/`.
- `{% theme_styles %}` writes `@font-face` rules (`font-display: swap`) for the **chosen** option of each font token only,
  then the custom property as a quoted family with its fallback: `--font-heading:"Oswald",sans-serif;`.
  String options get the same quoted form with the `sans-serif` fallback.
- The token `default` and site values still name the option by `name`.
- No external font services.
- New problem codes:
  - `token.invalid_font_option`: an option object without `name`, or with an unknown `fallback`. Error, path `theme.json`.
  - `token.missing_font_file`: a `files[].path` that doesn't exist in `assets/`, isn't `.woff2`, or leads outside `assets/`. Error, path `theme.json`.

### Checker fixes (no format change)

- `template.unsafe_url` treats an output as safe when its last filter is `safe_url`, `asset_url` or `absolute_url`,
  or when it outputs a variable whose `assign` in the same template ended with one of those filters.
- The spec's Tags section says arguments to `{% render %}` and `{% section %}` can't take filters: `assign` first.

## Not in v1

| Request | Why later |
|---|---|
| Forms, lead delivery, query strings, filtering the listing | Hosting concerns; they belong to whatever serves the site. Static forms are valid v1 markup. |
| Image field defaults resolved like `asset_url` | Additive; v1.1. |
| Enforcing `guardrails.contrast` | Needs a definition of which token pairs to check (open question 33); v1.1. |

## Consequences

- Conformance cases are added for each of the five (rich text including hostile input, section ids and arguments,
  lists including `site.invalid_link` inside items, `absolute_url`, fonts with `@font-face` output).
  Existing expected HTML changes where font custom properties gain quotes and a fallback.
- `spec/theme-format.md` is updated in the same change; nothing ships that the spec doesn't describe.
- Open questions 11 (section isolation) changes: sections still don't see the caller's variables, except those passed as arguments.
- `automobile` is updated to use all five, and its numbered-slot workarounds are removed.
