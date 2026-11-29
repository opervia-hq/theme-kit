# Open questions

Questions the format spec (AGENTS.md §5) does not answer yet. Each records the simplest option we picked so the format stays backward compatible. Settled behaviour and every problem code are documented in [`spec/theme-format.md`](../spec/theme-format.md).

## Format and validation

1. **Unknown properties are ignored** in `theme.json`, schemas, front matter and `site.json`. Should the validator warn about likely typos instead?
2. **Empty front matter** (`---` immediately followed by `---`) is `layout.invalid_front_matter`, since an empty string is not JSON. Should it mean "no front matter"?
3. **A layout with broken front matter is left out** of the loaded theme rather than loaded without data.
4. **Allowed characters for `font` and `choice` token values** are letters, digits, spaces, commas, hyphens and underscores, so the values are safe to write into CSS. Font names with quotes, periods or non-ASCII letters are rejected. Widen if real fonts need it.
5. **`length` tokens are non-negative.** Negative lengths (e.g. `-1px`) are rejected.
6. **Brand field types are not checked.** §5.2 shows `image` and `text` but doesn't list the allowed types.
7. **Values are not checked against their field or brand type**: a `number` field with `"default": "ten"`, a site field value of the wrong type, or text longer than `maxLength`. Field names in theme `defaults` and site `sections` are not checked against the schema either. Only `"required": true` on brand slots is enforced (`site.missing_brand`).
8. ~~**`layout.unknown_section` checks layouts only**, by text match.~~ **Resolved:** the text match is gone. Compiling analyzes every layout, component and snippet through `ITemplateEngine`, so section tags are found in all templates and ignored inside `{% comment %}` and `{% raw %}`. The code keeps its `layout.` name because codes are stable, though it now applies to components and snippets too.

## Rendering

9. **URLs in data are encoded but not scheme-checked.** A `link` field or image `url` of `javascript:…` is HTML-encoded, but it would still be a working `href`. Should `link` and image URLs be limited to `http`, `https`, relative and `mailto`? This belongs with `richtext` sanitization.
10. **`{% theme_styles %}` links `assets/theme.css`** with a `<link>` tag rather than inlining it, so theme CSS never has to be escaped.
11. **Sections are isolated like `{% render %}`**: they see `site`, `records`, `record`, `fields` and `variant`, but not the layout's `assign`ed variables.
12. **Component templates are renderable as partials** with `{% render "components/<name>" %}` (no `fields` or `variant`). Snippets use the bare name. Is the direct component render useful, or should only `{% section %}` render components?
13. **Fluid exposes a few JSON array properties** (`records.Count`, `records.Parent`, `records.Root`). They only reach the JSON model built for that render, never the caller's data file or any .NET object (tests prove this), so they are left alone.
14. **Non-ASCII text is written as character references** (`é` → `&#xE9;`) because output uses `HtmlEncoder.Default` (AGENTS.md §6.1). It is valid HTML, but larger and harder to read in source.
15. **Record lookup compares text**: `record` layouts match the request key against the string form of each record's `data.key` value, so `2024` matches the number `2024`. The first match wins.
16. **Token values are checked once per render, up front**, so a host-supplied invalid token fails the render even if that layout doesn't use `{% theme_styles %}`.
17. **Render problems point at the layout**, not the section or snippet where the failure happened; the message carries the detail. Fluid doesn't report which partial was running when a limit was hit.
18. **Unknown snippets are found only at render time** (`render.error`). Analysis already lists every `{% render %}` name, so compiling could report them; that needs a new code (e.g. `template.unknown_snippet`).
19. **The collection-size limit is `render.error`**, since there is no dedicated code for it.

## Command line

20. **`render` still writes the page when only site values have problems**, and exits `1`. That matches how resolution falls back, but a script can't tell "rendered with warnings" from "failed" by exit code alone; it has to check whether HTML was written. Should there be a separate exit code, or a `--strict` option?
21. **A layout or record that doesn't exist is a usage error (`2`)**, not a problem, because it's a wrong argument rather than something wrong with the theme. The dev server (slice 7) will turn the same cases into 404 pages.
22. **`validate` prints nothing to standard output when the theme is valid**, so its output is only problems; the summary line goes to standard error.
23. **Problem paths for site and data files are the file names**, not paths relative to the theme, since those files usually live outside it.
24. **`render` validates the whole theme first**, so a problem in an unrelated layout blocks rendering this one. This keeps "renders" and "valid" in step; it may be too strict while a theme is half-built.
25. **The starter's sample `site.json` and `data.json` sit in the theme folder**, beside `theme.json`, so `render` works right after `init`. They aren't part of the theme format: the loader ignores files it doesn't know. The dev server uses them when `--site` and `--data` aren't given.

## Dev server

26. **Site value problems show the error page**, while `render` still writes the page in that case. In a browser, a page that silently uses fallback values would hide the problem.
27. **Requests are handled one at a time.** Each one re-reads and re-checks the whole theme (a few milliseconds for the starter), which keeps the server simple and always current. A large theme might feel slow; a file watcher with a cache would be the next step.
28. **There is no live reload** (the browser doesn't refresh itself); you refresh the page.
29. **Asset links are refused even inside the theme**, e.g. `assets/img` linked to another folder in the same theme. Simplest rule that can't be tricked; widen if themes need it.
