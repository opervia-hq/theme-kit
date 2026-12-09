# 0006: Data schemas (`data/<list>.schema.json`) and the record key rule

- **Status:** accepted
- **Date:** 2026-12-07
- **Amends:** 0005 (package contents and refusals)

## Context

Format v1 defines the shape of the data file (named lists of records, a key per record layout) but not what a record
contains. Field names and types are an unwritten agreement between a theme and its data: to learn what a theme needs, someone
has to read its templates. Nor does the spec say whether `/property/42` finds a record whose key is the number `42`.
`theme.json` stays the design contract (tokens, brand, defaults); data shapes live in their own files.

Format v1 is frozen. Every theme valid today stays valid, no existing conformance case's expected HTML changes, and a code
added for something that used to be valid is a warning.

## Decision

### Files

- One optional file per list: `data/<list>.schema.json`, where `<list>` is the name layouts use in `data.source`
  (`"source": "properties"` → `data/properties.schema.json`). Strict JSON, like other theme files.

```json
{
  "name": "properties",
  "key": "slug",
  "fields": {
    "slug":        { "type": "text", "required": true },
    "title":       { "type": "text", "required": true, "maxLength": 120 },
    "status":      { "type": "choice", "options": ["for-sale", "for-rent", "sold", "under-offer"] },
    "price":       { "type": "number" },
    "listed":      { "type": "date" },
    "description": { "type": "markdown" },
    "address":     { "type": "object", "fields": { "street": { "type": "text" }, "city": { "type": "text" } } },
    "photos":      { "type": "list", "item": { "type": "image" } },
    "agent":       { "type": "object", "fields": { "name": { "type": "text" }, "photo": { "type": "image" } } }
  }
}
```

- `name` must equal the file name.
- `key` is optional. When present it names a field of type `text` or `number`, and every `record` layout reading this list
  must use the same `data.key`.
- `required` (default `false`), `options` (for `choice`) and `maxLength` (for `text`) work as in component schemas.
- `data/` holds only `*.schema.json` files. Sample data (`data.json`, `data*.json` at the root, `dev/`) stays outside the
  format and is never packaged.

### Types

- The component field types: `text`, `markdown` (rich text: the Markdown subset, rendered like a `richtext` field), `number`,
  `boolean`, `choice`, `link` (the safe URL rule), `image` (`{ url, alt, width, height }`) and `color`.
- Plus: `date` (an ISO 8601 date or date-time, as text), `object` (named `fields`) and `list` (`item`: one field definition,
  of any type).

### Nesting

- At most two levels below the record. A record field may be an `object` or a `list`. The fields of that object, or its list
  item, may themselves be one `object` or `list` whose fields are simple types. Anything deeper is `data.nesting_too_deep`,
  an error in the schema file.

### Record key rule

- The requested key (`render --key`, the `dev` URL segment, `render_layout`'s `key`) matches a record when the record's key
  value, written as text, equals it exactly (ordinal, case-sensitive). This applies with or without a schema.
- "Written as text" means:
  - a string, as it is;
  - a number in plain decimal form: no exponent, no `+`, no trailing zeros after the point (`42`, `-3`, `4.5`, `1000000`);
  - `true` or `false` for a boolean.
- A record whose key is missing, null, an object or an array never matches. So does a number with no exact plain form within
  28 significant digits (e.g. `1e300`).
- The first match in list order wins.
- **What changes.** The renderer compared a number *as written in the data file*, so `"id": 42.0` or `4.2e1` matched only
  `/…/42.0` or `/…/4.2e1`. Now all three match `/…/42`, and `/…/42.0` matches nothing.
  - Keys written as plain integers or strings behave as before. That covers every example theme and conformance case.
  - No conformance case's expected HTML changes.

### Checks

| Code | When | Severity | Path |
|---|---|---|---|
| `data.invalid_schema` | A schema file breaks the rules above: invalid JSON, an unknown type, `name` ≠ file name, `choice` without `options`, a `key` that isn't a `text` or `number` field, or a `record` layout whose `data.key` differs from the schema's `key` | error | the schema file, or the layout |
| `data.nesting_too_deep` | A schema nests more than two levels below the record | error | the schema file |
| `data.missing_schema` | `validate`: a layout reads a list that has no schema file | warning | the layout |
| `package.missing_data_schema` | `package`: a layout reads a list that has no schema file | error | the layout |
| `template.undeclared_field` | `validate`: a template reads `record.x`, `records[i].x` or a section argument's `.x` that the list's schema doesn't declare | warning | the template, with `:line` |
| `package.undeclared_field` | `package`: the same as `template.undeclared_field` | error | the template, with `:line` |
| `data.missing_field` | A sample data record lacks a `required` field | warning | data file, see below |
| `data.invalid_field_type` | A sample value doesn't fit its type (`"15990"` for `number`, an unsafe `link`, a `date` that isn't ISO 8601, text longer than `maxLength`, a value not in `options`) | warning | data file, see below |
| `data.unknown_field` | A sample record has a field the schema doesn't declare | warning | data file, see below |

- Each code has one severity. A missing schema and an undeclared field are warnings from `validate` and errors from `package`, so
  they have one code each way, as the spec requires.
- **Sample data checks** run in `validate`, `render`, `dev` and `render_layout`, on the data file each one reads:
  - `validate` reads `--data <file>` (a new option) or, without it, the theme folder's `data.json` if there is one;
  - `render` reads `--data`;
  - `dev` reads `--data` or the theme's `data.json`;
  - `render_layout` reads its `data` argument or the theme's `data.json`.

  `package` runs the same checks as `validate`, and they stay warnings. Their path is the data file name, then `#`, then the
  value's full path, e.g. `data.json#properties[2].price`. Only lists that have a schema are checked.
- Dynamic access (`record[key]`) can't be checked and is allowed.
- Every new check `validate` makes is a warning or concerns a file no v1 theme has, so every valid v1 theme stays valid.

### Rendering

- Schemas don't change what renders. Values are still untrusted and rendered exactly as before. The schema is a contract and a
  check, not a converter: warnings from sample data never stop a page.

### Package (amends 0005)

- `data/*.schema.json` files are included in the package and listed in `package.json`.
- `package` refuses a theme with `package.missing_data_schema` or `package.undeclared_field`, as well as any other error.

### MCP

- `describe_format` covers schemas, and `explain_problem` covers the new codes.
- `render_layout` reports sample data warnings among its problems.
- New tool `scaffold_schema(list, sample)`. It reads a sample data file (`sample`, relative to the theme folder) and writes
  `data/<list>.schema.json` with types inferred from the records, and returns the path it wrote.
  - Nothing is marked `required`, and `key` is left out.
  - It never overwrites, and it is refused for a package.
  - Inference:
    - a string is `text`, or `date` when every value is ISO 8601;
    - a number is `number`, and a boolean is `boolean`;
    - an object with `url` is `image`, and any other object is `object`;
    - an array is `list` with an inferred `item`;
    - mixed values are `text`;
    - nesting stops at the two-level limit, and anything deeper becomes `text`.

### Public API (checked for this decision)

- A host can already set `site.url` through the public API: `SiteResolver.Resolve(…).Site with { Url = … }`, then
  `ThemeRenderer.RenderAsync`. That stays public when the API is reduced.
- `ThemeCheck.Run` accepts a `.optheme` path, so a host checks a package the same way it checks a folder.

## Consequences

- Spec: a "Data schemas" section, the key rule under record layouts, the new codes, `data/` in the theme layout and the
  package contents, and `--data` for `validate`.
- Conformance:
  - a numeric-key case: `"id": 42` and `"id": 42.0` are both found by `42`;
  - a case with schemas and sample data that produces the warnings above.

  No existing case changes.
- The themes add schemas for every list they read:
  - `automobile`: `data/inventory.schema.json`;
  - `realty`: `data/properties.schema.json` and `data/agents.schema.json`;
  - `minimal`: a schema for the list its `page` layout reads.

  `realty`'s format request about relations stays open: schemas describe the embedded agent, they don't join lists.
- Order of work:
  1. The package specification and conformance case (decision 0005).
  2. This decision.
  3. The public API reduction, before the first release, so 0.1.0 ships with the small surface. `RenderLimits`, already public,
     stays public and is how a host sets the limits: `ThemeCheck.Run` takes it instead of an engine.
  4. The checks, the `package` refusals and the conformance cases. The themes add their schemas before their CI packages them.
  5. `scaffold_schema` last.
