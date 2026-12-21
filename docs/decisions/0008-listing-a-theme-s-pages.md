# 0008: Listing a theme's pages

- **Status:** accepted
- **Date:** 2026-12-17
- **Builds on:** 0006 (record keys), 0007 (public API for hosts)

## Context

Decision 0007 gave hosts the dev server's routes: `ThemeRoutes.Match` turns a path into a layout and a key. A host that
renders pages ahead of time, instead of on each request, needs the other direction: **which paths does a theme answer
for this data, and which record does each record page show?**

The answer depends on rules only the kit should hold:

- which layouts are pages at `/`, `/<layout>` and `/<layout>/<key>`;
- the record key rule (decision 0006): a key written as text, the first matching record in list order, and keys that
  never match;
- how a key is percent-encoded so `ThemeRoutes.Match` decodes it back.

A host that wrote these again could list a page the renderer can't show, or miss one it can, and drift as the rules
change. The theme format doesn't change.

## Decision

Add to `Opervia.ThemeKit.Format`:

```csharp
IReadOnlyList<ThemePage> ThemePages.List(Theme theme, JsonObject? data)
```

`ThemePage` has `Layout`, `Source` (the layout's `data.source`, or null for a layout without data), `Key` (record pages
only), `Path` (percent-encoded) and `RecordIndex` (record pages only: the record's index in the `Source` list). Like the
other host types, it has no public constructor. `Source` was added in the release after 0.3.0, so a host can tell which list
a page's record comes from without reading the layouts' front matter, which isn't public.

- **Which pages:** `/` for `home`; `/<layout>` for every other `list` layout or layout without data; and
  `/<layout>/<key>` for each record a `record` layout can show. A list layout is listed even when the data lacks its
  list: rendering it then fails, exactly as in the dev server, so the host sees the problem instead of a missing page.
- **One page per key, the record the renderer shows.** A record gets no page when its key matches nothing, when an
  earlier record has the same key, or when it isn't an object, because rendering that key would show a different
  record or none. Only the key is looked at: a record page is listed even if another of the record's values makes
  rendering it fail (open question 83).
- **A key that isn't valid UTF-16 matches nothing.** A string key holding a lone surrogate, escaped in JSON
  (`"\ud800"`) or put in a node by code, is written as no text at all, like `null`, for the renderer and for
  `ThemePages` alike. It gets no page, and can't be requested: in the dev server, `/<layout>/%ED%A0%80` is not found.
  Nothing throws: before this, an escaped lone surrogate in one record's key made `RenderAsync` throw for every key
  looked up after it in that list.
- **Reading such text never throws.** System.Text.Json parses an escaped lone surrogate but throws when the value is
  read as a string (`GetValue<string>`, `TryGetValue<string>`, `ToJsonString`). One internal reader in Format,
  `JsonText.Read`, catches that and also checks strings built in code; the record key rule and `DataChecker` use it.
  `DataChecker` reports such a value in a field the schema types as text, the key included, as
  `data.invalid_field_type` ("Must be text, found text that isn't valid Unicode (a lone surrogate)."). That's a
  warning, like every data problem, and no new code: the value is not the text the schema asks for.
- **Only paths that reach the page.** A key that is empty, or `.` or `..` (removed by URL normalisation), gets no page.
  A layout named `assets` gets none: `/assets/…` is the theme's assets.
- **Order is stable:** layouts by name (ordinal), record pages in list order, so two calls with the same input give
  the same list.
- **Encoding:** each segment with `Uri.EscapeDataString`, the inverse of the routes' decoding, so `/` in a key is
  `%2F` and stays one segment.
- **The record key rule has one home.** `RecordKey` moves from Rendering to Format (still internal) so the renderer
  and `ThemePages` share it.

## Consequences

- `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` go to 0.3.0 (additions only; Rendering changes
  internally and depends on the new Format). The CLI and MCP server go to 1.0.2: they check data with `DataChecker`
  and render through the same record key rule, and the release workflow tags releases by the CLI's version. On a
  theme with a data schema, data with a lone surrogate in a text field used to crash `validate --data` and `render`,
  fail every `dev` page with 500 and fail `render_layout`. Now each reports a warning and renders the records that are
  fine. A page that outputs the bad value still fails with `render.error` (open question 83).
- Tests run the real CLI, dev server and MCP server on such data, with the bad value in the key and in another field.
- `PublicApiTests` pins `ThemePage` and `ThemePages`. A test lists keys that need encoding and checks that every
  listed path matches back to its page and renders its record.
- Pagination (decision 0007) will add pages per list layout here when it comes, with its own decision record.
- Records with no page aren't reported. A host that wants to warn about them can compare the list with its data; if
  that proves common, a later minor version can add the reasons (open question 81).
