# Opervia theme format, version 1

> **Status: frozen from the 1.0 release.** Version 1 was finalised when Theme Kit 1.0 was released, not before: decisions taken while it was unpublished could still change it. From that release on, a theme that is valid under this page stays valid, and renders the same HTML, in every later release of version 1. A change that would break that needs a new `formatVersion`. Additions that keep every valid theme valid and rendering the same may still come within version 1. Keys marked *accepted, not checked yet* are read and kept but not enforced; a later check on one of them is a warning, never an error. [Open questions](../docs/open-questions.md) tracks them.

This file is the reference for a theme package, the site and data files it renders with, the tags and filters templates can use, the command line, and every problem code. [Conformance](#conformance) is its executable part.

## Theme package

```text
<theme>/
├── theme.json                         required: the design contract
├── layouts/<name>.liquid              at least one: one per page type
├── components/<name>/<name>.liquid    a component's template
├── components/<name>/<name>.schema.json   a component's fields and variants
├── snippets/<name>.liquid             optional: partials for {% render %}
├── data/<list>.schema.json            optional: what a record in a data list holds
└── assets/                            optional: theme.css, images, fonts
```

Names come from file and folder names: `layouts/home.liquid` is the layout `home`, `components/hero/` the component `hero`, `snippets/card.liquid` the snippet `card`. Only `.liquid` files directly inside `layouts/` and `snippets/` count. Any other file in the theme folder is ignored, so a theme can keep a README or sample `site.json` next to `theme.json`.

### Package file (`.optheme`)

A theme leaves a developer's machine as one file, written by [`opervia-theme package`](#command-line) (decision 0005). `validate`, `render`, `dev` and the MCP server read it wherever they take a theme folder, and check it exactly as packaged.

**Contents.** Exactly the files the format defines: `theme.json`, the `.liquid` files directly inside `layouts/` and `snippets/`, each component's `<name>.liquid` and `<name>.schema.json`, the [data schemas](#data-schemas) (`.schema.json` files directly inside `data/`), and every file under `assets/`. Never a README, `site.json`, data files, `dev/` or any other file. Symbolic links and junctions are refused (`package.unsafe_path`), never followed.

**The file** is a zip archive named `<name>-<version>.optheme`, from `theme.json`'s `name` and `version` (characters other than ASCII letters, digits, `.`, `_` and `-` become `-`; leading dots and hyphens are dropped). At its root, next to the theme's files, is `package.json`:

```json
{
  "packageVersion": 1,
  "name": "starter",
  "version": "0.1.0",
  "formatVersion": 1,
  "themeKit": "1.0.0",
  "files": {
    "assets/theme.css": "sha256-0eEZB/0YnTef7zyM4oFd8eBIBU6ALsf+FwlHk1tBxpM=",
    "layouts/home.liquid": "sha256-VVMlr5KihS7shOjmUGpgCEOEd/KpSNWhfGhfdtUpeeU=",
    "theme.json": "sha256-bfGbd4ssQfAxpEa+kmGDv7pVWQVsO6dR+OZPXKB6Fao="
  }
}
```

`files` lists every other entry with `sha256-` and the base64 SHA-256 of its bytes. `package.json` lists no hash of itself. `themeKit` is the version of the tool that wrote the package; `formatVersion` is `theme.json`'s (1 when it has none).

**Reproducible bytes.** The same files always give the same package, byte for byte, so its SHA-256 identifies a release. Another implementation reproduces them by writing:

- Entries in ordinal order of their paths (`package.json` among them), with forward slashes, relative to the theme root.
- Each entry as a local file header with version needed `20`, flags `0x0800` (UTF-8 names), method `0` (stored, not compressed), time `0` and date `0x0021` (1980-01-01 00:00), the CRC-32 and both sizes, no extra field, then the bytes. No data descriptors.
- A central directory in the same order: version made by `20` (MS-DOS), the same fields, no extra field or comment, disk `0`, internal and external attributes `0`, then the end of central directory record with no comment. No Zip64.
- `package.json` as UTF-8 without a byte order mark: the properties in the order shown, two-space indents, `\n` line ends, `"key": value` with one space after the colon, a final `\n`, `files` sorted like the entries. Strings escape only `"`, `\` and control characters, so base64's `+` and `/` appear as they are.

**Reading.** Entries may be stored or deflated. A package is checked before anything in it is used, and one that breaks any rule is refused whole: see [Package](#package) problems. The limits are 10,000 entries (`package.json` included) and 50,000,000 bytes uncompressed in all, checked before anything is decompressed; `package` refuses to write a theme over them. Folder entries (a name ending in `/` with no data) are skipped.

### `theme.json`

```json
{
  "formatVersion": 1,
  "name": "starter",
  "version": "0.1.0",
  "tokens": {
    "color.primary": { "type": "color",  "default": "#C8102E" },
    "font.heading":  { "type": "font",   "options": ["Inter", "Montserrat"], "default": "Inter" },
    "radius.card":   { "type": "length", "default": "8px" },
    "density":       { "type": "choice", "options": ["compact", "comfortable"], "default": "comfortable" }
  },
  "brand": {
    "logo":    { "type": "image", "required": true },
    "tagline": { "type": "text", "maxLength": 80 }
  },
  "defaults": {
    "hero": { "variant": "split", "fields": { "headline": "Find your next car" } }
  },
  "guardrails": { "contrast": "AA" }
}
```

| Key | Rule |
|---|---|
| `formatVersion` | Required. Must be `1`. |
| `name` | Required, non-blank text. |
| `version` | Required, non-blank text, e.g. `0.1.0`. |
| `tokens` | Optional. Design tokens by name; see below. |
| `brand` | Optional. Brand slots the site fills in, by name; see below. |
| `defaults` | Optional. The theme's values for its sections, by component name or [section id](#section-ids-and-arguments): `variant` and `fields`, with the same shape as a site's [`sections`](#site-values). They sit between the site's values and the schema's defaults. |
| `guardrails` | Optional. `contrast`, e.g. `"AA"`. *Accepted, not checked yet.* |

A **token** is a named design value that becomes a CSS custom property (`color.primary` → `--color-primary`):

| Key | Rule |
|---|---|
| `type` | Required: `color`, `length`, `font` or `choice` (see [Token values](#token-values)). |
| `default` | Required. A valid value for the type, and one of `options` when there are options. |
| `options` | Required for `choice`, optional for `font`: the values a site may choose from. Strings; a `font` option may also be an object with its own font files (see [Fonts](#fonts)). |

A **brand slot** is something every site supplies itself, such as its logo:

| Key | Rule |
|---|---|
| `type` | The kind of value, e.g. `image` or `text`. *Accepted, not checked yet.* |
| `required` | `true` if every site must supply it (`site.missing_brand` otherwise). Default `false`. |
| `maxLength` | For text: the longest value allowed. *Accepted, not checked yet.* |

### Component schema

`components/<name>/<name>.schema.json` describes what a component can be given:

```json
{
  "name": "hero",
  "variants": ["split", "full-bleed"],
  "fields": {
    "headline":  { "type": "text",  "maxLength": 70, "default": "Welcome" },
    "image":     { "type": "image", "alt": "required" },
    "cta_label": { "type": "text",  "default": "Browse" },
    "cta_link":  { "type": "link",  "default": "/" }
  }
}
```

| Key | Rule |
|---|---|
| `name` | Required. Must equal the folder name. |
| `variants` | Required, at least one, no repeats. The first is the default. A template reads the chosen one as `variant`. |
| `fields` | Optional. Fields by name; a template reads them as `fields.<name>`. |

Each field:

| Key | Rule |
|---|---|
| `type` | Required; one of the field types below. |
| `default` | Optional. The value used when neither the site nor the theme's `defaults` give one. Without it, the field is empty (`nil`). |
| `options` | Required for `choice`, non-empty. |
| `maxLength` | For `text` and `richtext`: the longest value allowed. *Accepted, not checked yet.* |
| `alt` | For `image`: `"required"` when the image must have alt text. *Accepted, not checked yet.* |
| `item` | Required for `list`: the fields of one item, by name, written like the component's own fields. Any type except `list`; at least one field. |
| `maxItems` | Optional, for `list`: the most items a site may give, at least 1. Without it, the 10,000-item [limit](#output-and-limits) applies. |

| Field type | Value |
|---|---|
| `text` | A string. Encoded on output. |
| `richtext` | A string of Markdown, written as HTML from a small subset (see [Rich text](#rich-text)). A value that isn't a string is output like any other value. |
| `number` | A number. |
| `boolean` | `true` or `false`. |
| `choice` | One of the field's `options`. |
| `link` | A URL string. Values from the site must be [safe](#links-and-styles) (`site.invalid_link`). |
| `image` | An object: `{ "url": "/assets/hero.jpg", "alt": "…", "width": 1200, "height": 600 }`. |
| `color` | A color string, e.g. `#0055AA`. |
| `list` | An array of objects, one per item, each with the fields named in `item`. One level: an item can't hold another list. |

A `list` field repeats a group of fields, such as the links of a menu:

```json
"nav": {
  "type": "list",
  "maxItems": 8,
  "item": { "label": { "type": "text", "maxLength": 24 }, "link": { "type": "link" } },
  "default": [ { "label": "Inventory", "link": "/listing" } ]
}
```

A template loops over it: `{% for item in fields.nav %}<a href="{{ item.link | safe_url }}">{{ item.label }}</a>{% endfor %}`. A site's list replaces the theme's whole list; items are not merged one by one. Within an item, each value is used as given: an item's field `default` is not filled in.

Apart from `link` and `list` (including `link` fields inside items), values are not yet checked against their field type: a `number` field given `"ten"` renders `ten`.

### Layouts, snippets and assets

A **layout** is a whole page: `layouts/<name>.liquid`, with optional [front matter](#layout-front-matter) that declares the data it shows. The only front matter key is `data`. A layout without `data` renders with site values only.

A **snippet** is a partial: `snippets/<name>.liquid`, rendered with `{% render "<name>" %}`.

**Assets** are served at `/assets/<path>` (see `asset_url`). `assets/theme.css`, if present, is linked by `{% theme_styles %}`.

## Reading a theme

### JSON files

`theme.json`, component schemas (`components/<name>/<name>.schema.json`) and layout front matter are strict JSON:

- Comments, trailing commas and duplicate property names are errors.
- Property names are case-sensitive (`formatVersion`, not `FormatVersion`).
- An unknown property is a warning, `theme.unknown_property`, that names it and suggests a close defined name (a likely typo). Otherwise it is ignored, so a theme written for a newer format still loads in an older tool. This applies to data schemas too; `site.json` has its own rules (`site.unknown_field`).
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

#### Record keys

A `record` layout shows the first record in `data.source`, in list order, whose `data.key` property, **written as text**, equals the requested key exactly (case-sensitive). The requested key is `render --key`, the `<key>` in the dev server's `/<layout>/<key>`, or `render_layout`'s `key`; all three follow this rule.

| Key value in the data | Written as text |
|---|---|
| A string | The string as it is: `"042"` is `042`, `"42.0"` is `42.0`. |
| A number | Plain decimal form: no exponent, no `+`, no leading zeros, no trailing zeros after the point, and `-` only when it isn't zero. `42`, `42.0` and `4.2e1` are all `42`; `5e-1` is `0.5`; `1e6` is `1000000`. A number whose plain form needs more than 28 digits before or after the point (`1e300`, `1e-30`) matches nothing. |
| `true` or `false` | `true` or `false`. |
| Missing, `null`, an object or an array | Nothing: the record never matches. |

### Data schemas

A theme may say what a record in each data list holds, in `data/<list>.schema.json`, where `<list>` is the name layouts use in `data.source` (`"source": "properties"` → `data/properties.schema.json`). Schemas are optional and change nothing that renders: values are still untrusted and rendered exactly as without them. They are a contract and a check (decision 0006). A layout that reads a list with no schema is `data.missing_schema`, a warning.

```json
{
  "name": "properties",
  "key": "slug",
  "fields": {
    "slug":        { "type": "text", "required": true },
    "title":       { "type": "text", "required": true, "maxLength": 120 },
    "status":      { "type": "choice", "options": ["for-sale", "for-rent", "sold"] },
    "price":       { "type": "number" },
    "listed":      { "type": "date" },
    "description": { "type": "markdown" },
    "address":     { "type": "object", "fields": { "street": { "type": "text" }, "city": { "type": "text" } } },
    "photos":      { "type": "list", "item": { "type": "image" } }
  }
}
```

| Key | Rule |
|---|---|
| `name` | Required: the file name without `.schema.json`. |
| `key` | Optional: the field `record` layouts look records up by. It must be a `text` or `number` field, and every `record` layout reading this list must use it as `data.key`. |
| `fields` | The record's fields by name. |

A field has a `type` and, optionally, `required` (`true` or `false`, default `false`). Types:

| Type | Value | Extra keys |
|---|---|---|
| `text` | A string | `maxLength`: at least 1 |
| `markdown` | A string of the Markdown subset (see [Rich text](#rich-text)) | |
| `number` | A number | |
| `boolean` | `true` or `false` | |
| `choice` | One of `options` | `options`: required, non-empty |
| `link` | A [safe URL](#links-and-styles) | |
| `image` | `{ "url", "alt", "width", "height" }` | |
| `color` | A [color](#token-values) | |
| `date` | An ISO 8601 date or date-time, as a string | |
| `object` | An object | `fields`: required, at least one |
| `list` | An array | `item`: required, one field definition of any type |

**Nesting:** at most two levels of `object` and `list` below the record. A record field may be an `object` or a `list`; the fields of that object, or of its list item, may be one more `object` or `list` whose fields are simple types. A list of objects counts as one level. Anything deeper is `data.nesting_too_deep`.

`data/` holds only schema files; sample data (`data.json`, `dev/`) stays outside it. Any other problem in a schema file is `data.invalid_schema`. The MCP tool [`scaffold_schema`](#mcp-server) writes a first schema from sample data.

#### Sample data

`validate`, `render`, `dev` and the MCP tools check the data they read against the schemas, list by list; a list with no schema, or a list the data doesn't have, isn't checked. Every problem is a warning, so a page still renders exactly as without schemas:

- `data.missing_field`: a field marked `required` has no value, or `null`. Optional fields may be missing or `null`.
- `data.invalid_field_type`: a value doesn't fit its type (see the table above; text length counts characters; text that isn't valid Unicode, such as an escaped lone surrogate, is never text), or the list isn't a list of objects.
- `data.unknown_field`: a record, or an object in it, has a field the schema doesn't declare.

Objects and list items are checked to the bottom. A problem's path is the data file's name, `#`, then the value's path: `data.json#properties[2].price`, `data.json#properties[0].address.city`, `data.json#properties[1].photos[3]`. `package` runs the same checks as `validate` and still writes the package.

#### Template reads

Compiling a theme also checks the fields its templates read against the schemas, as `template.undeclared_field` warnings at the template and line:

- In a `record` layout, `record.x`; in a `list` layout, `records[0].x`, `records.first.x`, `records.last.x` and a loop variable's `.x` (`{% for car in records %}{{ car.x }}`).
- The same values passed on: a section's arguments (`{% section "card", car: car %}`), which the component sees along with its caller's `record` or `records`; and a snippet's arguments (`{% render "card", car: car %}`, `with … as`, `for … as`), which are all a snippet sees.
- Below the record: an `object`'s fields, a `list`'s items (`[0]`, `first`, `last`, a loop variable; `size` is allowed), and an `image`'s `url`, `alt`, `width` and `height`. Names read below a simple value (`record.title.size`) aren't checked.

Dynamic access isn't checked: `record[name]`, and anything after it. Neither is a variable set by `assign` or `capture`, or a list with no schema. `package` refuses a theme with an undeclared read (`package.undeclared_field`) or a list without a schema (`package.missing_data_schema`).

### Token values

| Type | Accepted values |
|---|---|
| `color` | `#rgb`, `#rrggbb` or `#rrggbbaa` (hex digits, either case) |
| `length` | A non-negative number followed by `px`, `rem`, `em` or `%`, e.g. `8px`, `1.5rem`. `0` needs a unit. |
| `font` | Letters, digits, spaces, commas, hyphens and underscores, e.g. `Open Sans`: one font's name, written quoted with its fallback (see [Fonts](#fonts)). If `options` is given, the value must be the name of one of them. |
| `choice` | Same characters as `font`, and must be one of `options`. |

Token names use lowercase letters and digits in parts separated by single dots or hyphens (`color.primary`, `space-2`). Every token needs a `default`.

Token values are written into a `<style>` element, so these rules are allow-lists: anything else is rejected rather than escaped.

### Fonts

Fonts are self-hosted: a theme ships its font files in `assets/`, and no external font service is used. A `font` token's option may be a string, or an object that names the font and lists its files:

```json
"font.heading": {
  "type": "font",
  "default": "Oswald",
  "options": [
    { "name": "Oswald", "fallback": "sans-serif",
      "files": [ { "path": "fonts/oswald-400.woff2", "weight": 400 },
                 { "path": "fonts/oswald-700.woff2", "weight": 700, "style": "normal" } ] },
    { "name": "Merriweather", "fallback": "serif", "files": [ { "path": "fonts/merriweather-400.woff2" } ] },
    "Inter"
  ]
}
```

| Key | Rule |
|---|---|
| `name` | Required. The option's value: what the token's `default` and a site's value name. Same characters as a string option. |
| `fallback` | Optional: `serif`, `sans-serif` or `monospace`, the generic family used until the file loads or if it can't. Default `sans-serif`. |
| `files` | Optional. One entry per file. |
| `path` | Required in each file: a `.woff2` file in `assets/`, relative to it (`fonts/oswald-700.woff2`, not `assets/fonts/…` or `/fonts/…`), exactly as named on disk. |
| `weight` | Optional, in each file: a number from 1 to 1000. Default `400`. |
| `style` | Optional, in each file: `normal` or `italic`. Default `normal`. |

`choice` options are strings only.

`{% theme_styles %}` writes one `@font-face` rule for each file of the **chosen** option of each `font` token, with `font-display: swap`, and the custom property as the quoted name followed by its fallback:

```html
<style>@font-face{font-family:"Oswald";src:url("/assets/fonts/oswald-400.woff2") format("woff2");font-weight:400;font-style:normal;font-display:swap}
@font-face{font-family:"Oswald";src:url("/assets/fonts/oswald-700.woff2") format("woff2");font-weight:700;font-style:normal;font-display:swap}
:root{--font-heading:"Oswald",sans-serif;}</style>
```

Options that weren't chosen add nothing. A string option, or a `font` token without `options`, is written the same way with the `sans-serif` fallback and no `@font-face`: `--font-heading:"Inter",sans-serif;`. Use the property on its own, `font-family: var(--font-heading);`. A rule that another token already wrote (the same font chosen twice) is written once.

## Site values

A site supplies its values in `site.json` (strict JSON, like theme files):

```json
{
  "tokens":   { "color.primary": "#0055AA" },
  "brand":    { "logo": { "url": "/assets/logo.png", "alt": "Example Motors", "width": 160, "height": 40 }, "tagline": "Cars for everyone" },
  "sections": { "hero": { "variant": "full-bleed", "fields": { "headline": "Spring sale" } } }
}
```

| Key | Contents |
|---|---|
| `tokens` | Token values by name; each must be valid for the token's type and options. |
| `brand` | Brand slot values by name, any JSON value, e.g. an image object or a string. Templates read them as `site.brand.<name>`. |
| `sections` | Per component name, or per [section id](#section-ids-and-arguments): `variant` (one of its variants) and `fields` (values by field name). A name the component's schema doesn't declare is warned about (`site.unknown_field`). |

Every key is optional. Values are resolved against the theme in this order:

| What | Order |
|---|---|
| Section fields, one field at a time | site `sections.<name>.fields` → theme `defaults.<name>.fields` → schema field `default`; a section with an id has more steps (see [Section ids and arguments](#section-ids-and-arguments)) |
| Section variant | site `sections.<name>.variant` → theme `defaults.<name>.variant` → the schema's first variant; likewise |
| Tokens | site `tokens` → token `default` |

A site value that breaks a rule is reported (see [Site problems](#site-values-1)) and the next value in the order is used, so a site with problems still renders. Two problems keep the site's list instead: a list longer than `maxItems` is cut to its first `maxItems` items, and an unsafe `link` inside an item is left out of that item.

## Rendering

A layout renders with these variables:

| Variable | Contents |
|---|---|
| `site.tokens` | Resolved token values by name, e.g. `site.tokens["color.primary"]` |
| `site.brand` | The site's brand values |
| `site.url` | The site's origin, e.g. `https://www.example.com`: scheme, host and optional port, no trailing slash and no path. Supplied by whatever renders the page (see below), never read from `site.json`. Empty when there is none. |
| `records` | `list` layouts: the first `pageSize` items of the data's `data.source` list (all items without `pageSize`) |
| `record` | `record` layouts: the first item of `data.source` whose `data.key` property equals the requested key (see [Record keys](#record-keys)) |

Inside a section, the component's template also has `variant`, `fields` and the tag's [data arguments](#section-ids-and-arguments).

`site.url` comes from the host, because only the host knows where the page will live: `render --url <origin>` (otherwise none), `dev` uses its own address (`http://localhost:5555`), and the MCP tool `render_layout` takes an optional `url`. A hosting product supplies the site's domain. The value must be an `http` or `https` origin: a host name in ASCII (an international name in its `xn--` form) or a bracketed IPv6 address, an optional port, and at most a trailing `/`, which is dropped. Anything else, such as a path, query, fragment or user name, stops the render with `render.error`.

The **data file** is a JSON object whose properties are lists of records, read with the same strict rules as theme files:

```json
{ "inventory": [ { "slug": "2024-example-suv", "year": 2024, "make": "Example", "model": "SUV", "price": 32990 } ] }
```

A layout's `data.source` names one of the lists. Records can hold any JSON values; they usually come from an API the theme author doesn't control, so they are treated as untrusted (see [Output and limits](#output-and-limits)). Rendering a layout whose `data.source` list is missing is an error; a `record` layout with no matching record is "not found".

Templates use standard Liquid: `if`, `unless`, `case`, `for`, `assign`, `capture`, `comment`, `raw` and the standard filters, plus the tags and filters below.

### Tags

| Tag | Output |
|---|---|
| `{% section "name" %}` | Renders component `name`. Inside it, `variant` and `fields` hold the section's resolved values. Like `{% render %}`, it sees `site`, `records` and `record`, but not variables the layout created with `assign` or `capture`. Takes an optional `id` and data arguments: see [Section ids and arguments](#section-ids-and-arguments). |
| `{% theme_styles %}` | `<style>:root{--color-primary:#0055AA;…}</style>`, one custom property per token in `theme.json` order (`color.primary` → `--color-primary`), with each `@font-face` rule of the chosen fonts on its own line before `:root` (see [Fonts](#fonts)), then `<link rel="stylesheet" href="/assets/theme.css">` on a new line if the theme has `assets/theme.css`. |
| `{% render "name" %}` | Standard Liquid: renders `snippets/name.liquid` in its own scope. Nothing else can be rendered: a component is placed with `{% section "name" %}`, and `{% render "components/name" %}` is `template.component_render`. |
| `{% include "name" %}` | Not supported: a `template.parse_error` that points to `{% render %}`. Standard Liquid's `include` shares the caller's variables; every partial here is isolated, and takes what it needs as `render` arguments. |

Arguments to `{% render %}` and `{% section %}` can't take filters: `{% render "card", link: record.link | safe_url %}` is a `template.parse_error`. Assign first, then pass the variable: `{% assign link = record.link | safe_url %}{% render "card", link: link %}`.

### Section ids and arguments

```liquid
{% section "vehicle-grid", id: "home-latest" %}
{% for record in records %}{% section "vehicle-card", vehicle: record, position: forloop.index %}{% endfor %}
{% section "promo", id: "home-promo", vehicle: records.first %}
```

After the name come any number of `key: value` arguments, separated by commas.

- **`id`** names one placement of a component, so a site can give it its own values. It must be a quoted string of lowercase letters and digits in parts joined by single hyphens (`home-latest`), must not be any component's name, and places one component: the same id may appear in several layouts (they share their values), but always with the same component. A section with an id must have its component's name written as a quoted string. `id` is not a variable inside the section.
- **Data arguments** are any other names. Their values are evaluated where the tag is, so loop variables and `assign`ed values can be passed, and inside the section each is a variable with that name (`{{ vehicle.model }}`). They are untrusted data like any other value. These names are reserved, because the section already has them or would hide the layout's own: `id` (the placement id), `fields`, `variant`, `site`, `records` and `record`. Passing one is `layout.reserved_section_argument`.

A site's `sections` and the theme's `defaults` may be keyed by an id as well as by a component name. Each field, and the variant, is resolved for an id in this order, from the first that gives one:

1. site `sections.<id>`
2. site `sections.<name>`
3. theme `defaults.<id>`
4. theme `defaults.<name>`
5. the schema's `default` (for the variant: the schema's first variant)

A section without an id uses steps 2, 4 and 5. So a site value under the component's name applies to every placement that doesn't override it, and a value under an id applies to that placement only.

### Filters

| Filter | Example | Result |
|---|---|---|
| `money` | `{{ 32990 \| money }}`, `{{ 19.5 \| money }}` | `$32,990`, `$19.50` (US format; whole numbers have no decimals) |
| `number` | `{{ 12345 \| number }}`, `{{ 1234.5 \| number }}` | `12,345`, `1,234.5` |
| `asset_url` | `{{ "img/logo.png" \| asset_url }}` | `/assets/img/logo.png` (each path part URL-escaped) |
| `safe_url` | `{{ fields.cta_link \| safe_url }}` | The URL unchanged when it is [safe](#links-and-styles), otherwise `""`. |
| `absolute_url` | `{{ "/inventory" \| absolute_url }}` | `https://www.example.com/inventory`: `site.url` before a path that starts with one `/`. Without a `site.url` the path is unchanged. Any other [safe](#links-and-styles) URL (absolute, `//host/…`, relative without a leading `/`) is unchanged; an unsafe URL becomes `""`. For canonical links, Open Graph tags and sitemaps. |
| `markdown` | `{{ record.description \| markdown }}` | The value as HTML from the [rich text](#rich-text) subset, like a `richtext` field. Text and numbers are rendered (a number as its text); nil, `true`, `false`, arrays and objects render `""`. The value is still untrusted, and the subset is what keeps it safe. |
| `raw` | `{{ value \| raw }}` | Same as `{{ value }}`: still HTML-encoded. |

`money` and `number` also accept numeric strings such as `"32990"`; any other value is returned unchanged.

### Output and limits

All output is HTML-encoded. Data usually comes from an API the theme author doesn't control, so a `<script>` in any value renders as text. Encoding escapes exactly five characters, `<`, `>`, `&`, `"` and `'` (as `&lt;`, `&gt;`, `&amp;`, `&quot;` and `&#x27;`), in text and attribute values alike. Pages are UTF-8, and every other character (`é`, `नमस्ते`, `+`, an emoji) is written as itself, except characters that aren't text: control characters U+0000 to U+001F other than tab, line feed and carriage return, the noncharacters U+FFFE and U+FFFF, and a lone surrogate are each written as U+FFFD (�), so a NUL in data never reaches the page. That keeps data inside text and inside **quoted** attribute values; an output in an unquoted attribute value is an error (see [Links and styles](#links-and-styles)). `raw` doesn't change this. Text captured with `{% capture %}` is encoded once, when it is captured, and not again when it is written out. Filters, comparisons, `contains` and `size` see a captured value's visible text, with the entities decoded, so a filter gives the same result as on the raw value, and that result is encoded once. With `Tom & <b>Jerry</b>` captured as `c`, `{{ c | truncate: 9 }}` writes `Tom &amp; ...` (an entity is never cut) and `{{ c | strip_html }}` writes `Tom &amp; Jerry`. Markup written in the capture is text to a filter as well: `strip_html` removes it, and other filters write it as encoded text. The one exception is [rich text](#rich-text), which is written as the subset's HTML.

### Rich text

A `richtext` field's value, and the result of the `markdown` filter, is Markdown written as HTML. Only this subset becomes markup:

| Markdown | HTML |
|---|---|
| A blank line between paragraphs | `<p>…</p>` around each |
| A single newline inside a paragraph (also two trailing spaces or `\`) | `<br>` |
| `**strong**` or `__strong__` | `<strong>strong</strong>` |
| `*em*` or `_em_` | `<em>em</em>` |
| `[text](url)`, and `[text]` with a `[text]: url` line | `<a href="url">text</a>` when the URL is [safe](#links-and-styles); otherwise the text alone. A link title is dropped. |
| Lines starting `- ` (or `* `, `+ `) | `<ul><li>…</li></ul>` |
| Lines starting `1. ` (or `1) `) | `<ol><li>…</li></ol>`; a list starting at another number gets `start`, e.g. `<ol start="3">` |

- Everything else is written as encoded text, as it was typed: HTML (`<b>`, `<script>`), headings (`#`), quotes (`>`), code (`` ` ``, fences, indented lines, which lose their indent), rules (`---`), images (`![alt](url)`), autolinks (`<https://…>`) and tables.
- Lists have one level. A list inside a list item is written as its lines of text, joined by `<br>`.
- In a list whose items are separated by blank lines, each item's paragraphs get `<p>`; otherwise an item's text is written directly in the `<li>`.
- Text is HTML-encoded like all output: `<`, `>`, `&` and quotes are escaped, and every other character is written as itself (`é`, not `&#xE9;`). Markdown entities such as `&copy;` are decoded, then encoded again, so `&copy;` is written `©`.
- Input nested too deeply to parse is written as encoded text.
- In `list` fields, `richtext` item fields are converted too. Brand slots are not fields and are never rich text; use `markdown` on them if needed.

The HTML is written as it is, not encoded again. A filter that changes rich text gives ordinary text, which is encoded: `{{ fields.body | append: "!" }}` writes the `<p>` tags as text, and so does `raw`. `default` keeps a non-empty value as it is. `contains` and `size` work on the HTML, and `assign` and `capture` keep it as it is.

### Links and styles

Encoding stops data from breaking out of a **quoted** attribute value, so an output inside an attribute value must be in quotes: `class="{{ record.t }}"`, never `class={{ record.t }}`. In an unquoted value a space in the data starts a new attribute (`a b onmouseover=alert(1)`), and no encoding can prevent that, so it is an error, `template.unquoted_attribute`. Encoding also doesn't stop data from choosing what a URL does: `href="javascript:…"` is perfectly encoded and still runs. So URLs have one rule, used for `link` fields and by the `safe_url` filter:

- **Safe:** relative URLs (`/inventory`, `page?x=1`, `#top`, `//cdn.example.com/a`) and URLs using `http:`, `https:`, `mailto:` or `tel:`, in any letter case.
- **Refused:** every other scheme, including `javascript:` and `data:`, and any URL containing a space, tab, newline or other control character (browsers ignore some of those inside a scheme, so `java	script:` would run). Write spaces as `%20`.

A site's `link` field value that is refused is reported as `site.invalid_link`, and the theme's value is used instead. In templates, end every output that starts an `href` or `src` value with `| safe_url`, or with `| asset_url` or `| absolute_url`, whose results are always safe too. Compiling warns (`template.unsafe_url`) when one doesn't. A variable is also accepted when the output has no filters of its own and the variable was set with `{% assign %}` in the same template:

- every `assign` to it in that template ends with one of those three filters;
- one of them runs before the output on every path to it (an `assign` inside `{% if %}`, `{% case %}` or a loop body doesn't count after that block);
- nothing else in the template sets it (`capture`, a `for` or `tablerow` variable, `increment`, `decrement`).

```liquid
{% for record in records %}
  {% assign link = record.link | safe_url %}
  <a href="{{ link }}">{{ record.model }}</a>
{% endfor %}
```

Outputs after a fixed start, like `href="/vehicle/{{ record.slug }}"`, can't choose the scheme and need nothing.

**Brand values, and any other site or data values, reach CSS only through `{% theme_styles %}`**, where each token value is checked against its type before it is written. Writing data straight into CSS, in a `style="…"` attribute or a `<style>` element, can change any style on the page; compiling warns (`template.data_in_style`). Declare a token and use its CSS variable instead: `style="color: var(--color-primary)"`.

| Limit | Value |
|---|---|
| Template size | 200 KB per file (reported as `template.too_large`) |
| Nesting of `render` and `section` | 20 levels |
| Work per render | 100,000 steps (each tag, output and loop iteration counts) |
| Output per render | 5,000,000 characters |
| Items in any list | 10,000 |
| Time per render | 2 seconds |

A render that hits a limit stops with a problem naming the limit (see [Render problems](#render)); it never hangs.

## Command line

The `opervia-theme` tool works on one theme folder at a time.

```text
opervia-theme init <folder>
opervia-theme validate <theme> [--data <file>]
opervia-theme render <theme> --layout <name> [--site <file>] [--data <file>] [--key <value>] [--url <origin>] [--out <file>]
opervia-theme dev <theme> [--port <number>] [--site <file>] [--data <file>]
opervia-theme package <theme> [--out <folder>]
```

| Command | What it does |
|---|---|
| `init` | Creates the starter theme in a new or empty folder: a `home` list layout, a `vehicle` record layout, a `hero` component with a `richtext` intro, a `site-nav` component with a `list` of links placed twice by section id (`main-nav`, `footer-nav`), three snippets, `assets/theme.css` and a logo, plus sample `site.json` and `data.json` to render with. It never writes into a folder that has anything in it (exit `2`). |
| `validate` | Reads the theme, checks its JSON and compiles its templates, then prints every problem found by any of the three steps to standard output. A one-line summary goes to standard error. It also checks [sample data](#sample-data) against the theme's data schemas: `--data <file>`, or else the theme folder's `data.json`, or else its `dev/data.json`. Those problems are warnings. A `--data` file that can't be read is `data.invalid_json` (exit `1`); the theme folder's own file that can't be read is left unchecked, with a note on standard error, because it isn't part of the theme. |
| `render` | Validates the theme the same way, then renders one layout with the given site values and data. The HTML goes to standard output, or to `--out`. Problems go to standard error. |
| `dev` | Serves the theme for a browser at `http://localhost:5555/` until stopped with Ctrl+C (see [Dev server](#dev-server)). |
| `package` | Validates the theme the same way, then writes it as one file, `<name>-<version>.optheme`, in `--out` (default: the current folder, created if missing). It holds only the files listed under [Package file](#package-file-optheme), never `site.json`, data files, `dev/` or a README. Problems go to standard error; with any error nothing is written (exit `1`), with only warnings the package is written. Standard output gets three lines: the package's path, `size: <bytes> bytes` and `sha256: <hex>`. The same theme always gives the same bytes. A list read without a data schema is `package.missing_data_schema`, and a template reading a field its schema doesn't declare is `package.undeclared_field`: both errors, where `validate` only warns. A symbolic link or junction anywhere in those files is `package.unsafe_path`; more than 9,999 files or 50,000,000 bytes in all is `package.too_large`. |

`validate`, `render` and `dev` also take a `.optheme` package wherever they take a theme folder. The package is checked as a package first (see [Package](#package) problems); a package that breaks any of those rules is refused whole and nothing in it is read. Then its theme is checked and rendered exactly as packaged. With a package, `dev` reads no `site.json` or `data.json` unless `--site` or `--data` names one, and serves `/assets/…` from the package.

`render` options:

| Option | Meaning |
|---|---|
| `--layout <name>` | Required. The layout to render, e.g. `home` for `layouts/home.liquid`. |
| `--site <file>` | Site values ([Site values](#site-values)). Without it, theme defaults apply. |
| `--data <file>` | Data, a JSON object of lists, e.g. `{ "inventory": [ … ] }`. Read with the same strict JSON rules as theme files, then checked against the theme's data schemas ([sample data](#sample-data) warnings). `render` reads no data unless `--data` names a file. |
| `--key <value>` | For a `record` layout: the value of its `data.key` property to show. |
| `--url <origin>` | The site's origin for `site.url` and `absolute_url`, e.g. `https://www.example.com`. Without it there is none, and `absolute_url` leaves paths as they are. A value that isn't an origin is `render.error` (exit `1`). |
| `--out <file>` | Write the HTML to this file (UTF-8) instead of standard output. |

Each problem is printed on its own line as `path: code: message`, or `path: code: warning: message` for a warning, for example:

```text
snippets/card.liquid:1: template.parse_error: Invalid 'if' tag (column 6)
components/hero/hero.liquid:4: template.unsafe_url: warning: href="{{ fields.cta_link }}" lets data choose the URL's scheme, e.g. javascript:. End the output with | safe_url.
```

Warnings never change the exit code: a theme with only warnings is valid, renders, and exits `0`. In `dev`, warnings are printed to the server's console and the page is served.

| Exit code | Meaning |
|---|---|
| `0` | No errors (there may be warnings). For `render`, the HTML was written. |
| `1` | Errors were printed. `render` writes no HTML when the theme, the site file or the data file can't be used, or the render fails. If only the site's values have problems, the page is still rendered with the theme's fallbacks, and the exit code is still `1`. |
| `2` | Usage error: an unknown command or option, a missing value, a theme folder or input file that doesn't exist, or a layout or record that doesn't exist. Nothing is written to standard output. For `dev`, also a port that's invalid or already in use. |

### Dev server

`opervia-theme dev <theme>` listens on `http://localhost:5555/` (or `--port`). Every request reads the theme, site and data from disk again and checks the theme in full, so an edit shows on the next refresh. `site.url` is the server's own origin, e.g. `http://localhost:5555`, so `absolute_url` links work in the preview.

It answers this machine only: a connection that doesn't come from a loopback address gets 403, even if it sends `Host: localhost`. A request for any other host name is rejected.

| Path | Response |
|---|---|
| `/` | The `home` layout. |
| `/<layout>` | A `list` layout, or a layout without `data`. |
| `/<layout>/<key>` | A `record` layout, showing the record whose `data.key` property is `<key>`. |
| `/assets/<path>` | A file from the theme's `assets/` folder, with its content type. |

- **Site values and data:** `--site` and `--data`, or else the theme folder's own `site.json` and `data.json` when they exist (the starter has both), or else none. With no `data.json`, the data is `dev/data.json` if it exists. [Sample data](#sample-data) warnings go to the console with the theme's warnings.
- **Problems:** any error from the theme, the site file, the data file or the render is shown as an error page (status 500) that lists each problem's path, code and message. Unlike `render`, errors in the site's values also show the error page instead of the page. Warnings, from the theme or the site (`site.list_too_long`), are printed to the console and the page is served.
- **Not found (404):** an unknown layout or record, a record layout without a key, a key on a layout that isn't a record layout, or a missing asset. The page lists the theme's layouts.
- **Assets:** every `/assets/…` request is resolved to a full path on disk, and anything outside the theme's `assets/` folder is not found (404). The path is checked as the browser sent it, before any clean-up, so `../`, `%2e%2e/`, `..%2f`, `..%5c` and absolute paths are all refused. Segments that are `.` or `..`, `\` (encoded or not, on every OS), encoded `/`, drive letters and NUL are refused even when they would stay inside the folder, and so are links (symbolic links or junctions).
- **Other methods:** only `GET` and `HEAD` are answered; anything else gets 405.
- Responses are sent with `Cache-Control: no-store`, so the browser always asks again.

### MCP server

`opervia-theme-mcp <theme>` is a local [Model Context Protocol](https://modelcontextprotocol.io) server for one theme folder, so an AI assistant can check and preview the theme it is editing. It speaks MCP over standard input and output and nothing else: no network, no commands. Like `dev`, it reads the theme again for every call. Started without a folder, or with one that doesn't exist, it prints its usage to standard error and exits `2`.

Started with a `.optheme` package instead, it checks and renders the package exactly as packaged, and the theme is read-only: `scaffold_component` and `scaffold_schema` are refused. `site` and `data` are read only when a call names them, relative to the folder that holds the package.

| Tool | Arguments | Returns |
|---|---|---|
| `validate_theme` | none | `valid`, the number of `errors` and `warnings`, and every problem, as `validate` finds them. |
| `render_layout` | `layout`; optional `key`, `site`, `data`, `url` | The `html` (null when a problem stopped the render) and every problem, as `render` finds them. Without `site` or `data`, the theme folder's own `site.json` and `data.json` (else `dev/data.json`) are used when they exist, as in `dev`. [Sample data](#sample-data) warnings are among the problems; `validate_theme` reports them too, for the default data file. `url` is `site.url`, as `render --url`; without it there is none. |
| `explain_problem` | `code` | This page's entry for the code: its category, severity, when it is raised and what its path points at. |
| `describe_format` | none | This page. |
| `scaffold_component` | `name`; optional `variants` | Creates `components/<name>/<name>.liquid` and `<name>.schema.json`, with a `headline` and a `link` field, valid with no warnings. Never overwrites. |
| `scaffold_schema` | `list`, `sample` | Creates `data/<list>.schema.json` from the records of `list` in the sample data file `sample`, and returns its path and `notes` on what couldn't be inferred. A string is `text`, or `date` when every value is ISO 8601; a number is `number`, a boolean `boolean`; an object with `url` is `image`, any other object `object`; an array is `list` with an inferred `item`; mixed values, and a list or object nested past the [two-level limit](#data-schemas), are `text`. Nothing is `required` and there is no `key`. The list name may use letters, digits, `_` and `-`. Never overwrites. |

Every problem has `path`, `code`, `severity` (`error` or `warning`), `message` and `text`, the one-line form the CLI prints.

**Paths:** the server only reads and writes inside its theme folder. `site` and `data` are paths relative to it, e.g. `samples/site.json`. A backslash is a separator on every OS (`samples\site.json` is the same file), and a drive prefix (`C:`) makes a path absolute on every OS, so a path is accepted or refused the same way everywhere. Absolute paths, paths that lead outside the folder (`../site.json`), and paths through a symbolic link or junction are refused, before anything is read. A component name is a plain name (lowercase letters and digits in parts joined by hyphens, e.g. `promo-banner`), never a path. A refused path, an unknown layout or code, an existing component or data schema, or a list the sample doesn't have is a tool error with a message that says why.

## Problems

Every problem has a **path**, a **code** and a **message**.

- **Path** is relative to the theme root and uses forward slashes. When the line is known it ends in `:line` (1-based), for example `theme.json:4` or `layouts/home.liquid:6`. Line numbers in front matter count from the top of the layout file.
- **Code** is stable: tools and scripts may depend on it. A code keeps its meaning and severity in every release of version 1; a code added later for something that was valid is a warning. Messages may change.
- **Severity:** every problem is an error unless this page marks its code as a warning. Errors make a theme invalid and stop it from rendering. Warnings point at something risky, are reported the same way, and stop nothing. A theme is valid when it has no errors.
- Validating a theme means all three steps: **reading** it (theme, invalid JSON and front matter problems), **checking** its JSON (theme, token, defaults, component and front matter rules) and **compiling** its templates (template problems, the other `layout.*` codes, and the `defaults.*` checks for keys that aren't component names, since only the templates say which section ids exist). `opervia-theme validate` reports the problems from all three.

The CLI prints one problem per line and exits `0` (no errors), `1` (errors) or `2` (usage error); see [Command line](#command-line).

### Theme

| Code | Raised when | Path |
|---|---|---|
| `theme.missing_manifest` | There is no `theme.json` at the theme root. Nothing else in the theme is checked. | `theme.json` |
| `theme.invalid_json` | `theme.json` or a component schema cannot be read as JSON (see [JSON files](#json-files)). Nothing else in that file is checked. | the file, with line |
| `theme.missing_property` | `name` or `version` is missing or blank. | `theme.json` |
| `theme.unsupported_format_version` | `formatVersion` is missing or is not `1`. | `theme.json` |
| `theme.unknown_property` | **Warning.** `theme.json`, a component schema, a data schema or a layout's front matter has a property the format doesn't define, e.g. `fomatVersion` or a token's `defualt`. It is ignored. The message gives the property's full name and, when a defined name is close, suggests it. Names inside `tokens`, `brand`, `defaults` and `fields` are the theme's own, and values that are free JSON (defaults and field values) aren't checked. | the file, with line |
| `theme.missing_layouts` | `layouts/` has no `.liquid` files. Not raised when a layout exists but its front matter is unreadable. | `layouts` |

### Tokens

| Code | Raised when | Path |
|---|---|---|
| `token.invalid_name` | A token name breaks the [naming rule](#token-values). | `theme.json` |
| `token.invalid_type` | `type` is missing or is not `color`, `length`, `font` or `choice`. The token's other checks are skipped. | `theme.json` |
| `token.missing_default` | A token has no `default`. | `theme.json` |
| `token.default_not_in_options` | A `choice` token's default is not in `options` (or it has no `options`), or a `font` token with `options` has a default not among them. | `theme.json` |
| `token.invalid_default` | The default is not a valid value for the token's type (see [Token values](#token-values)). | `theme.json` |
| `token.invalid_option` | An entry in a `font` or `choice` token's `options` uses characters outside the allowed set, or a `choice` option is an object. | `theme.json` |
| `token.invalid_font_option` | A `font` option written as an object has no `name`, a `fallback` other than `serif`, `sans-serif` or `monospace`, a file `weight` outside 1–1000, or a file `style` other than `normal` or `italic` (see [Fonts](#fonts)). | `theme.json` |
| `token.missing_font_file` | A font file's `path` is missing, isn't a `.woff2` file, isn't in `assets/`, or leads outside it. Give the path relative to `assets/`, exactly as named on disk. | `theme.json` |

### Theme defaults

| Code | Raised when | Path |
|---|---|---|
| `defaults.unknown_section` | `defaults` has a key that is neither a component nor a [section id](#section-ids-and-arguments) used in a template. Found when compiling. | `theme.json` |
| `defaults.unknown_variant` | `defaults.<key>.variant` is not one of the variants of that component, or of the component the section id places. | `theme.json` |
| `defaults.unknown_field` | **Warning.** `defaults.<key>.fields` names a field that component (or the component the section id places) doesn't declare, or an item of a `list` field names a field its `item` doesn't declare, e.g. `defaults.site-nav.fields.links[2].lable`. Usually a misspelling. The value is passed to the template as given, as before this check. Raised for a section id's key when compiling. | `theme.json` |

### Components

| Code | Raised when | Path |
|---|---|---|
| `component.missing_template` | `components/<name>/` has no `<name>.liquid`. | `components/<name>/<name>.liquid` |
| `component.missing_schema` | `components/<name>/` has no `<name>.schema.json`. | `components/<name>/<name>.schema.json` |
| `component.name_mismatch` | The schema's `name` is not the folder name. | the schema |
| `component.missing_variants` | `variants` is missing or empty. | the schema |
| `component.duplicate_variant` | A variant is listed more than once (raised once per extra copy). | the schema |
| `component.invalid_field_type` | A field's `type` is missing or is not `text`, `richtext`, `number`, `boolean`, `choice`, `link`, `image`, `color` or `list`. Fields inside a list's `item` are checked the same way. | the schema |
| `component.missing_options` | A `choice` field has no `options`, or an empty list. | the schema |
| `component.missing_item` | A `list` field has no `item`, or `item` has no fields. | the schema |
| `component.nested_list` | A field inside a list's `item` is itself a `list`. | the schema |
| `component.invalid_max_items` | A `list` field's `maxItems` is less than 1. | the schema |

### Layouts and templates

| Code | Raised when | Path |
|---|---|---|
| `layout.invalid_front_matter` | Front matter has no closing `---`, is not valid JSON, or breaks a [`data` rule](#layout-front-matter). A layout whose front matter cannot be read is left out of the theme. | the layout, with line when known |
| `layout.unknown_section` | A layout, component or snippet uses `{% section "name" %}` and there is no component `name`. Found when compiling, so tags inside `{% comment %}` and `{% raw %}` are not checked; a section whose name is computed is checked only when it renders. | the template, with line |
| `layout.invalid_section_id` | A `{% section %}` tag's `id` is not a quoted string, breaks the [naming rule](#section-ids-and-arguments), is a component's name, or is already used with another component; or the tag has an `id` but its component's name is computed. | the template, with line |
| `layout.reserved_section_argument` | A `{% section %}` tag passes a reserved name as a data argument: `fields`, `variant`, `site`, `records` or `record`. Raised once per name per tag. | the template, with line |
| `template.parse_error` | A layout, component or snippet is not valid Liquid, or uses `{% include %}`, which isn't supported (use `{% render %}`). The message gives the column. Line numbers in layouts count from the top of the file, front matter included. | the template, with line |
| `template.too_large` | A layout, component or snippet is over 200 KB (UTF-8). | the template |
| `template.unquoted_attribute` | An output is inside an attribute value that isn't quoted, e.g. `<p class={{ record.t }}>` or `<img alt={{ record.name }}>`. A space in the data would start a new attribute, which no encoding prevents. Quote the value: `class="{{ record.t }}"`. | the template, with line |
| `template.component_render` | A template renders a component as a snippet, `{% render "components/<name>" %}`. Components are placed only with `{% section "<name>" %}`, which gives them their variant and fields. | the template, with line |
| `template.unsafe_url` | **Warning.** An output starts an `href` or `src` value (`href="{{ x }}"`, also unquoted or with single quotes) and its last filter isn't `safe_url`, `asset_url` or `absolute_url`, and it isn't a variable assigned with one of them (the exact rule is in [Links and styles](#links-and-styles)). | the template, with line |
| `template.data_in_style` | **Warning.** An output is inside a `style="…"` attribute or a `<style>` element. Values reach CSS only through tokens and `{% theme_styles %}`. | the template, with line |
| `template.undeclared_field` | **Warning.** A template reads a field of a data record that the list's [data schema](#data-schemas) doesn't declare: `record.x` in a `record` layout, `records[0].x` or a loop variable's `.x` in a `list` layout, or the same through a section's or snippet's argument. Also a name an `image` doesn't have, or a name read from a `list` other than an item, `first`, `last` or `size`. Dynamic access (`record[name]`) isn't checked. | the template, with line |
| `template.unknown_filter` | **Warning.** A template uses a filter name the renderer doesn't have, e.g. `saf_url` for `safe_url`. Such a filter does nothing: the value is written unchanged. Filter names are case-sensitive; the message suggests a filter with a close name. | the template, with line |

### Site values

These check a site's values (`site.json`) against the theme. Apart from `site.invalid_json`, the site still renders: the value in question is ignored and the next value in the [resolution order](#site-values) is used, except where the table says otherwise. Paths are the site file's name; the message names the value, e.g. `sections.site-header.fields.nav[2].link`.

| Code | Raised when | Path |
|---|---|---|
| `site.invalid_json` | The site file cannot be read as JSON (see [JSON files](#json-files)). | the site file, with line |
| `site.unknown_token` | `tokens` names a token the theme doesn't declare. | the site file |
| `site.invalid_token_value` | A token value is not valid for the token's type, or not one of its `options` (see [Token values](#token-values)). | the site file |
| `site.missing_brand` | A brand slot the theme marks `"required": true` is missing or `null`. | the site file |
| `site.unknown_section` | `sections` has a key that is neither a component nor a [section id](#section-ids-and-arguments) used in a template. | the site file |
| `site.unknown_variant` | `sections.<key>.variant` is not one of the variants of that component, or of the component the section id places. | the site file |
| `site.unknown_field` | **Warning.** `sections.<key>.fields` names a field that component (or the component the section id places) doesn't declare, or an item of a `list` field names a field its `item` doesn't declare, e.g. `sections.site-nav.fields.links[2].lable`. Usually a misspelling. The value is not checked and is passed to the template as given, as before this check. | the site file |
| `site.invalid_link` | A value for a `link` field is not a string, or not a [safe URL](#links-and-styles), e.g. `javascript:…` or `data:…`. Inside a list item, the link is left out of that item and the rest of the list is kept. | the site file |
| `site.invalid_list` | A value for a `list` field is not an array of objects. | the site file |
| `site.list_too_long` | **Warning.** A list has more items than the field's `maxItems`. The first `maxItems` items are used. | the site file |

### Data

| Code | Raised when | Path |
|---|---|---|
| `data.invalid_json` | The data file cannot be read as JSON (see [JSON files](#json-files)), or is not a JSON object. | the data file, with line when known |
| `data.invalid_schema` | A data schema (`data/<list>.schema.json`) can't be read as JSON, or breaks a rule: `name` isn't the file name, a type isn't a data field type, `choice` without `options`, `maxLength` below 1, `object` without `fields`, `list` without `item`, or a `key` that isn't a `text` or `number` field. Also: a `record` layout's `data.key` differs from its list's schema `key`. | the schema file, or the layout |
| `data.nesting_too_deep` | A data schema nests `object` and `list` fields more than two levels below the record. | the schema file |
| `data.missing_schema` | **Warning.** A layout reads a list (`data.source`) that has no `data/<list>.schema.json`. | the layout |
| `data.missing_field` | **Warning.** A sample data record, or an object in it, has no value (or `null`) for a field its schema marks `required`. | the data file, `#`, the field, e.g. `data.json#properties[2].title` |
| `data.invalid_field_type` | **Warning.** A sample data value doesn't fit its field's type: `"15990"` for a `number`, an unsafe `link`, an `image` without a safe `url`, a `date` that isn't ISO 8601, text longer than `maxLength`, a value not in `options`, text that isn't valid Unicode (an escaped lone surrogate such as `"\ud800"`); or the list isn't a list of objects. | the data file, `#`, the value, e.g. `data.json#properties[2].price` |
| `data.unknown_field` | **Warning.** A sample data record, or an object in it, has a field its schema doesn't declare. | the data file, `#`, the field |

### Render

A render that fails returns exactly one of these instead of HTML. The path is the layout being rendered, even when the failure happened in a section or snippet it uses; the message says what failed. A layout or record that doesn't exist is reported as "not found" (an HTTP 404 in the dev server), not as a problem.

| Code | Raised when | Path |
|---|---|---|
| `render.max_steps_exceeded` | The render did more than 100,000 steps of work (see [Output and limits](#output-and-limits)). | the layout |
| `render.max_recursion_exceeded` | `{% render %}` and `{% section %}` were nested more than 20 levels deep, for example a snippet that renders itself. | the layout |
| `render.max_output_exceeded` | The output passed 5,000,000 characters. | the layout |
| `render.timeout` | The render took longer than 2 seconds. | the layout |
| `render.max_collection_exceeded` | A list passed 10,000 items, e.g. `(1..20000)`. | the layout |
| `render.error` | Anything else: an error Liquid raises while rendering, such as comparing text with a number (`{% if record.price > 0 %}` when the data has `"price": "15990"`) or dividing by zero, `{% render %}` of a name that isn't a snippet or `components/<name>`, a section with no component, a data file without the layout's `data.source` list, a `record` layout without a key, a token value supplied by the host that isn't valid, or a site URL that isn't an `http` or `https` origin (`render --url`, `render_layout`'s `url`). | the layout |

### Package

Raised by `opervia-theme package` when it writes a package, and by `validate`, `render`, `dev` and the MCP server when they read one. They never come from a theme folder checked in place. A package with any of them is refused whole. The last two are raised only by `package`: they are the warnings `data.missing_schema` and `template.undeclared_field`, which a package may not have, at the same path and with the same message.

| Code | Raised when | Path |
|---|---|---|
| `package.invalid_manifest` | The package has no `package.json` at its root, or it isn't a JSON object with `packageVersion` `1`, non-empty `name`, `version` and `themeKit` strings, a whole-number `formatVersion` and a `files` object whose values are `sha256-` and a base64 SHA-256, each path once. Also raised when the file isn't a readable zip archive at all. | `package.json`, or the package's file name |
| `package.hash_mismatch` | An entry's SHA-256 isn't the one `package.json` lists for it, or its data can't be read (corrupt, or an unsupported compression method). | the entry |
| `package.unlisted_entry` | The package has an entry that `package.json` doesn't list. Folder entries (a name ending in `/` with no data) are skipped. | the entry |
| `package.missing_entry` | `package.json` lists a file the package has no entry for. | the listed path |
| `package.unsafe_path` | Writing: a file the package would hold, or a folder on the way to it, is a symbolic link or junction, or its name can't be a package path (a backslash, colon or control character). Links are never followed, so a package can't take in anything outside the theme folder. Reading: an entry's path is absolute, has an empty, `.` or `..` segment, or has a backslash, colon or control character; an entry name appears more than once; or `package.json` lists such a path. | the file, folder or entry |
| `package.too_large` | The package has more than 10,000 entries (`package.json` included), its entries add up to more than 50,000,000 bytes uncompressed, an entry holds more data than its declared size, or the file is far larger than those limits allow. Checked before anything is decompressed, so a zip bomb is refused without being expanded. `package` refuses to write a theme over the same limits. | the entry, or the package's file name |
| `package.missing_data_schema` | `package`: a layout reads a list (`data.source`) that has no `data/<list>.schema.json`. A package says what data it reads. | the layout |
| `package.undeclared_field` | `package`: a template reads a field its list's [data schema](#data-schemas) doesn't declare (see [Template reads](#template-reads)). | the template, with line |

## Conformance

`spec/conformance/` is the executable part of this specification: any renderer for this format, whatever template engine it uses, must pass every case. Each case is a folder:

| File | Required | Contents |
|---|---|---|
| `theme/` | yes | A theme package. It must have no errors; warnings are allowed if `request.json` lists them. |
| `site.json` | no | Site values. Missing: none, so theme defaults apply. |
| `data.json` | no | Data. Missing: `{}`. |
| `request.json` | yes | What to render: `{ "layout": "vehicle", "key": "2023-example-sedan", "url": "https://www.example.com", "problems": ["site.json: site.invalid_link"] }`. `layout` is required; `key` is for `record` layouts; `url` is the host-supplied `site.url` (default: none); `problems` lists every expected problem, theme warnings and [sample data](#sample-data) warnings included, as `"path: code"` in any order (default: none). `package`, `{ "themeKit": "1.0.0", "sha256": "<lowercase hex>" }`, makes the case a package case: `theme/` is packaged with that `themeKit` value, the package's SHA-256 must be the one given, and the theme is checked and rendered from the package. No other properties. |
| `expected.html` | yes | The HTML the render must produce. |

A case passes when the theme compiles, the render succeeds, the problems are exactly those listed, and the HTML equals `expected.html` after normalising both: every run of whitespace becomes one space, whitespace between a `>` and the next `<` is removed, and the ends are trimmed. Everything else must match exactly, including encoding, comments and attribute order.

| Case | Shows |
|---|---|
| `list` | A `list` layout: `pageSize` caps `records`, `{% render %}` with arguments, `money` and `number`. |
| `record` | A `record` layout: the record found by `key`, `default`, loops and conditions on record values. |
| `overrides` | [Site values](#site-values) resolution: a value from each level (site, theme `defaults`, schema default), variants from the site, the theme and the first variant, token overrides, and the `theme.css` link. |
| `section-ids` | [Section ids and arguments](#section-ids-and-arguments): a site value by component name beating a theme default by id, a theme variant by id, site values by id, and data arguments from a loop and from `records.first`. |
| `list-field` | `list` fields: a site list cut to `maxItems` (`site.list_too_long`) with an unsafe link left out of one item, `forloop` and `size` on a list, and a list from the theme's `defaults`. |
| `absolute-url` | A host-supplied `site.url`: `absolute_url` on paths, absolute, scheme-relative, relative and unsafe URLs, after `asset_url`, and `site.url` itself, in a canonical link and Open Graph tags. |
| `fonts` | [Fonts](#fonts): `@font-face` rules for the chosen option only (default and site choices, weights and styles), fallbacks, a string option, a font token without options, and an unchosen option adding nothing. |
| `richtext` | [Rich text](#rich-text): a `richtext` field from the site, from the schema default and inside list items, the `markdown` filter on record data, hostile Markdown (HTML, `javascript:` links, entity tricks), text outside the subset, and a filter on rich text giving encoded text. |
| `untrusted-data` | Hostile data and site values stay inert: HTML is encoded once (also through `raw` and `{% capture %}`), a value with spaces and `onmouseover=` stays inside quoted `class` and `data-` attributes, `safe_url` drops a `data:` URL, an unsafe `link` and an invalid token fall back to the theme's values. |
| `data-schema` | [Data schemas](#data-schemas): a schema using every field type, a list of objects and nesting two levels deep; sample data that breaks it in every checked way (`data.missing_field`, `data.invalid_field_type`, `data.unknown_field`, in records, objects and list items); a snippet reading an undeclared field (`template.undeclared_field`); and the page rendered exactly as without the schema. |
| `numeric-key` | [Record keys](#record-keys): the requested key `42` finds a record whose key is the number `4.2e1`, not the string `"42.0"` before it, and the first match wins over a later `42`. |
| `package` | The [package file](#package-file-optheme): a theme with every kind of file plus a README, `site.json`, `data.json`, `dev/` and a stray file in `layouts/`, packaged to a known SHA-256 (only the format's files, reproducible bytes) and rendered from the package. |
| `captured-text` | Filters on `{% capture %}` output: `truncate`, `truncatewords`, `strip_html`, `upcase` and `append` work on the visible text of hostile, accented and entity-bearing values, never cut an entity, and encode their result once. |
| `unicode-text` | UTF-8 output: Hindi, accented text and an emoji in data, a site brand value, a `text` field and a `richtext` field are written as characters, while hostile input in Devanagari (`<script>`, quotes, `</li>`, a `javascript:` link) is still escaped or dropped, in text and in attributes. |

The suite runs with `dotnet test`. To add a case, add a folder; it is picked up automatically.
