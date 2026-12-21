# Open questions

Questions the format spec (AGENTS.md §5) does not answer yet. Each records the simplest option we picked so the format stays backward compatible. Settled behaviour and every problem code are documented in [`spec/theme-format.md`](../spec/theme-format.md).

## Format and validation

1. ~~**Unknown properties are ignored**~~ **Decided** (before 1.0): an unknown property in `theme.json`, a component schema, a data schema or layout front matter is a warning, `theme.unknown_property`, at the file and line, with its full name (`tokens.color.primary.defualt`) and a "did you mean" when a defined name is close. It is still ignored, so newer themes load in older tools. Names the author chooses (tokens, brand, defaults, fields) and free JSON values (defaults, field values) aren't checked. `site.json` keeps `site.unknown_field`. The starter theme, the conformance themes and both example themes have none.
2. **Empty front matter** (`---` immediately followed by `---`) is `layout.invalid_front_matter`, since an empty string is not JSON. Should it mean "no front matter"?
3. **A layout with broken front matter is left out** of the loaded theme rather than loaded without data.
4. **Allowed characters for `font` and `choice` token values** are letters, digits, spaces, commas, hyphens and underscores, so the values are safe to write into CSS. Font names with quotes, periods or non-ASCII letters are rejected. Widen if real fonts need it.
5. **`length` tokens are non-negative.** Negative lengths (e.g. `-1px`) are rejected.
6. **Brand field types are not checked.** §5.2 shows `image` and `text` but doesn't list the allowed types.
7. **Values are not checked against their field or brand type**: a `number` field with `"default": "ten"`, a site field value of the wrong type, or text longer than `maxLength`. **Partly resolved:** field names are now checked. A name in site `sections.<key>.fields` or theme `defaults.<key>.fields` that the schema doesn't declare, including inside list items, is a warning (`site.unknown_field`, `defaults.unknown_field`); the value is still passed to the template as given, so no valid theme's HTML changed. Value types are still not checked. Only `"required": true` on brand slots is enforced (`site.missing_brand`). `"alt": "required"` on `image` fields is read but not enforced either.
8. ~~**`layout.unknown_section` checks layouts only**, by text match.~~ **Resolved:** the text match is gone. Compiling analyzes every layout, component and snippet through `ITemplateEngine`, so section tags are found in all templates and ignored inside `{% comment %}` and `{% raw %}`. The code keeps its `layout.` name because codes are stable, though it now applies to components and snippets too.

## Rendering

9. ~~**URLs in data are encoded but not scheme-checked.**~~ **Mostly resolved:** `link` field values from the site are checked (`site.invalid_link`), `safe_url` applies the same rule in templates, and compiling warns when an `href`/`src` value starts with an output without it (`template.unsafe_url`). Still open:
   - Theme-authored link defaults (schema `default`, theme `defaults`) are not checked; they come from the theme author, not the API.
   - Image `url` values (`{url, alt, …}`) have no type check of their own; templates should pass them through `safe_url`, and the warning says so.
   - The warning covers `href` and `src` only, not `action`, `formaction`, `srcset`, `poster`, `xlink:href` or URLs inside `srcdoc`.
   - The check reads the template's literal text, so an attribute built across a `{% capture %}`, or written by a snippet, isn't seen.
10. **`{% theme_styles %}` links `assets/theme.css`** with a `<link>` tag rather than inlining it, so theme CSS never has to be escaped.
11. **Sections are isolated like `{% render %}`**: they see `site`, `records`, `record`, `fields`, `variant` and their data arguments (see 44), but not the layout's `assign`ed variables.
12. ~~**Component templates are renderable as partials**~~ **Decided** (before 1.0): no. `{% render "components/<name>" %}` is `template.component_render`, an error at the template and line that points to `{% section "<name>" %}`, and components are no longer registered as partials. The starter theme, the conformance themes and the example themes didn't use it.
13. **Fluid exposes a few JSON array properties** (`records.Count`, `records.Parent`, `records.Root`). They only reach the JSON model built for that render, never the caller's data file or any .NET object (tests prove this), so they are left alone.
14. ~~**Non-ASCII text is written as character references**~~ **Decided** (before 1.0): output escapes only `<`, `>`, `&`, `"` and `'` and writes every other character as UTF-8 text (`HtmlTextEncoder`). Attribute and URL rules are unchanged. This changed the HTML of the `captured-text` and `richtext` conformance cases (`·`, accented letters and `+` are now characters), and the `unicode-text` case covers it. A lone surrogate is written as U+FFFD, and so are C0 control characters other than tab, line feed and carriage return, and U+FFFE and U+FFFF (a NUL in data was written raw from this change until the fix).
15. ~~**Record lookup compares text**~~ **Resolved** by decision 0006 and the spec's "Record keys": a number is written in plain decimal form, so `42`, `42.0` and `4.2e1` all match `42`. Before, a number was compared as written in the data file, so `42.0` matched only `42.0`.
16. **Token values are checked once per render, up front**, so a host-supplied invalid token fails the render even if that layout doesn't use `{% theme_styles %}`.
17. **Render problems point at the layout**, not the section or snippet where the failure happened; the message carries the detail. Fluid doesn't report which partial was running when a limit was hit.
18. **Unknown snippets are found only at render time** (`render.error`). Analysis already lists every `{% render %}` name, so compiling could report them; that needs a new code (e.g. `template.unknown_snippet`).
19. ~~**The collection-size limit is `render.error`**~~ **Resolved:** it has its own code, `render.max_collection_exceeded`.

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

## Rendering, continued

30. **JSON-LD needs its own tag.** **Deferred to version 1.x** (before 1.0): JSON-LD output is added after the release, as an addition that keeps every valid theme valid and rendering the same. Until then, don't write data inside `<script>`. The question as it was: Structured data (`<script type="application/ld+json">`) is needed for SEO, e.g. a vehicle's schema.org `Product` or `Car`. Writing it by hand with `{{ … }}` inside `<script>` is unsafe: HTML encoding doesn't apply inside script text, and a value containing `</script>` ends the element. Proposal: a `{% json_ld %}` tag (or `json_ld` filter) that serializes a JSON value and escapes `<` as `\u003c` (and `>`, `&`, U+2028, U+2029 likewise), so nothing in the data can close the script element. Which values may it take: `record`, `fields`, a literal object built in the template, or all of them?
31. **`template.data_in_style` also fires for token values** (`style="color: {{ site.tokens.x }}"`). They are validated, but `var(--x)` from `{% theme_styles %}` is the supported way, so the warning keeps one rule with no exceptions.
32. **Warnings appear only in the dev server's console**, not in the browser, so a page with warnings looks normal. A small banner on the page would make them harder to miss, but would change the page being previewed.

## Specification (slice 9)

33. **`guardrails.contrast` is read but not checked.** §5.2 shows `"contrast": "AA"` without saying what it applies to (token pairs? which ones?) or which levels are allowed. The spec lists it as "accepted, not checked yet".
34. ~~**`{% include %}` works**~~ **Decided** (before 1.0): removed. `{% include %}` is a `template.parse_error` whose message points to `{% render "name" %}` with arguments, so every partial is isolated. The starter theme, the conformance themes and the example themes didn't use it.
35. ~~**Unknown filters are silently ignored**~~ **Decided** (before 1.0): compiling reports each filter name the engine doesn't have as `template.unknown_filter`, a warning at the template and line, with a "did you mean" when one filter name is close (`saf_url` → `safe_url`). The filter still does nothing, so output is unchanged. Names are case-sensitive, as in Liquid, so `Upcase` warns too and suggests `upcase`.

## MCP server (slice 10)

36. **Theme files are read through links.** The MCP server refuses links in the paths it is given, and the dev server refuses linked assets, but `ThemeLoader` follows a symbolic link or junction at `layouts/x.liquid`, in `components/` or `snippets/`, wherever it points. Template text can then reach a client, e.g. in a parse error. Should loading refuse links in a theme altogether (a new code, e.g. `theme.linked_file`)?
37. **One server per theme folder.** `opervia-theme-mcp` serves the folder it was started with, and a client needs one entry per theme. A server for a workspace of themes would need each tool to take a theme path, checked against an allowed root.
38. **`render_layout` returns the whole page** in the result, up to the 5,000,000-character output limit. A large page uses much of a model's context; a size cap or a summary option may be needed.

## Format v1 completion (decision 0003)

39. **A conformance case can't expect a failed render.** Every case must produce `expected.html`, so "comparing text with a number is `render.error`, not a crash" is tested per front door (engine, CLI, dev server, MCP) but isn't part of the conformance contract. A case without `expected.html` whose `request.json` lists the render problem would add it; that changes the case format, so it waits.
40. ~~**A Liquid error fails the whole page**~~ **Decided** (before 1.0): keep it. A Liquid error fails the whole page with `render.error`, so bad data stays visible in development instead of rendering a page with gaps. The question as it was:, e.g. `{% if record.price > 0 %}` with one record whose price is text. Shopify's Liquid writes an inline "Liquid error" and carries on. Failing is stricter and keeps bad data visible in development, but one malformed record takes the page down. The message also has no line number, because Fluid's error doesn't carry one.
41. **`{% liquid %}` with `assign` lines doesn't parse** in Fluid 3.0 (`End of tag '%}' was expected`). The spec doesn't list the `liquid` tag, so nothing promised breaks, but themes ported from Shopify may use it. List it as unsupported, or find out whether a different line form works?
42. **What counts as a `site.url` origin** wasn't fully specified in 0003. Chosen, as the simplest backward-compatible rule: one trailing `/` is accepted and dropped; otherwise the value is kept as given (letter case and port unchanged, no normalising); host names must be ASCII, so an international name is given in its `xn--` form. A bad `render --url` is `render.error` (exit `1`), as 0003 says for host values, although it is also a command-line argument that could be a usage error (exit `2`).
43. **`list` details 0003 left open.** Chosen, each the simplest backward-compatible option:
   - `maxItems` below 1 is an error with its own code, `component.invalid_max_items`. 0003 says "at least 1" but names no code; an error now can be relaxed later, while a check added after the freeze would break themes that validate today.
   - An unsafe `link` inside a site's list item is left out of that item (with `site.invalid_link` naming `…nav[2].link`); the rest of the list is kept. 0003 gives the path but not the fallback, and falling back to the theme's whole list for one bad link would lose the site's other items.
   - Item values are used as given: an item field's `default` is not filled in, and unknown item properties are kept, as for section fields.
   - A site list replaces the theme's whole list; items are not merged by position.
   - `maxItems` and link checks apply to site values only. A theme's own `default` or `defaults` list longer than `maxItems` is used in full, like other theme-authored values (question 7, question 9).
   - `site.list_too_long` is the first site problem that is a warning.
44. **Section id and argument details 0003 left open.** Chosen, each the simplest backward-compatible option (an error can be relaxed later; a check added after the freeze would break themes):
   - An `id` must be a quoted string, and a section with an `id` must name its component as a quoted string. Otherwise the id → component link isn't known when compiling, and a site couldn't be checked against it. Both are `layout.invalid_section_id`.
   - One id places one component. Using it with two components is `layout.invalid_section_id`: their schemas would have to share values.
   - `id` is not a variable inside the section. It could be added later without breaking anything, since no theme can pass it as data.
   - An argument given twice (`a: 1, a: 2`) keeps the last value, as Liquid does for `{% render %}`.
   - `defaults` keys that aren't component names are checked when compiling, because only templates say which ids exist; `ThemeValidator` alone no longer reports `defaults.unknown_section`. A full validation (load + validate + compile) reports it as before.
   - Resolution needs the ids, so `SiteResolver.Resolve` takes the renderer's `SectionIds`. A host that builds its own `ResolvedSite` adds an entry per id; when there is none, the renderer uses the component's entry.
   - A value under the component's name in the site beats a theme default under an id (0003's order). So a site that sets `sections.hero.fields.headline` overrides every placement, including ones the theme styled differently by id. The dev server serves the page and prints it to the console, as for theme warnings; `render` exits `0` when it is the only problem.
45. **Rich text details 0003 left open** (decision 0004 has the implementation). Chosen, each the simplest backward-compatible option:
   - A nested list is written as its lines of text joined by `<br>` inside the outer item, since 0003 says "one level" and "everything else is escaped text". Its `- ` markers stay visible.
   - Images are written as their Markdown source (`![alt](url)`), like the other unsupported syntax. They could become `<img>` later without breaking anything.
   - CommonMark's other spellings of the subset work, because the parser follows CommonMark: `_em_`, `__strong__`, `* ` and `+ ` bullets, `1)` numbers, two trailing spaces or `\` for a line break, and reference links (`[text]` plus a `[text]: url` line, which is not shown). Removing them later would break content; adding them later would change how existing text renders.
   - An ordered list that starts at another number keeps it (`<ol start="3">`), so "3. 4. 5." doesn't render as 1, 2, 3. 0003 shows `1. ` only.
   - A link title (`[x](/a "title")`) is dropped, keeping `<a>` to one attribute.
   - Text outside the subset loses its leading spaces (an indented code block shows as a plain paragraph).
   - A `richtext` value that isn't a string (question 7: values aren't type-checked) is output like any other value, encoded.
   - Filters that change rich text return encoded text, including `raw`; `default` on a non-empty value returns it unchanged, so it stays HTML. Writing filtered HTML raw would let `append` and `replace` arguments, which may be data, through unencoded.
   - Brand slots aren't converted, because they have no field type (question 6); `{{ site.brand.x | markdown }}` works.
   - Non-ASCII text is written as character references, as everywhere else (question 14).
   - `maxLength` on `richtext` (not checked yet, question 7) would count the Markdown, not the HTML.
46. **Font details 0003 left open.** Chosen, each the simplest backward-compatible option:
   - A file's `weight` (1–1000, default 400) and `style` (`normal` or `italic`, default `normal`) are checked, and a bad one is `token.invalid_font_option`, the code 0003 gives for a bad option object, rather than a third new code. Variable-font weight ranges (`"100 900"`) aren't supported; a range could be added later as a string form.
   - A font path must match a file in `assets/` exactly, letter case included, and end in `.woff2` in lower case. That keeps a theme that validates on Windows valid on Linux, and makes "leads outside `assets/`" impossible by construction: only paths the loader listed under `assets/` can match.
   - A `choice` option written as an object, even `{ "name": "compact" }`, is `token.invalid_option`. 0003 allows objects for fonts only; allowing them for `choice` later is backward compatible.
   - String options and `font` tokens without `options` are now written quoted with a fallback (`"Inter",sans-serif`), as 0003 says, so a value with a comma (`Inter, Arial`) becomes one quoted family name instead of a list. Commas are still accepted (question 4); a theme that wants a second family uses an option object's `fallback`, or writes it after `var(--font-…)` in its CSS.
   - The same `@font-face` rule needed by two tokens is written once. Two options with the same name: the first one counts.
   - A font file named in an option that no site chooses is still checked, so every option in `theme.json` stays usable.
   - The renderer checks the chosen option's files again when it writes styles (like token values, AGENTS.md §6.6), so a host that compiles a theme without validating it gets `render.error` instead of a broken `@font-face`.
47. **What the freeze promises** wasn't spelled out in 0003 beyond "a format change after the freeze needs a version bump". Chosen, as the simplest rule that keeps every valid v1 theme working:
   - Frozen means a theme valid under the v1 spec stays valid and renders the same HTML in every later v1 release. Anything that breaks that needs a new `formatVersion`.
   - Additions that can't change a valid theme's validity or output (a new filter or tag name, a new optional key, `site.url`-style host values) may still come within v1, like the v1.1 items in 0003's "Not in v1" table.
   - A check added later to a key marked *accepted, not checked yet* (`guardrails.contrast`, `maxLength`, `alt`, brand slot `type`) is a warning, never an error, so it can't make a valid theme invalid.
   - Problem codes are part of the contract: an existing code keeps its meaning and severity. A new code for something that was valid is a warning.
   - Bug fixes where the renderer did not follow this page are not format changes, even when they change output.

## Theme package (decision 0005)

48. **Entries are stored, not compressed.** 0005 allows stored or deflated entries and asks for a fixed compression level. Deflate's bytes depend on the compression library (the runtime's zlib build), so a runtime update, or another implementation, could make different bytes from the same theme, and the package's SHA-256 would stop identifying it. Stored entries depend on nothing but the files. Most of a theme's weight is fonts and images, which are compressed already. Readers still accept deflated entries, as 0005 says.
49. **The package file name is made safe.** `theme.json`'s `name` and `version` only have to be non-blank, so `package` turns every character other than ASCII letters, digits, `.`, `_` and `-` into `-` and drops leading dots and hyphens (`../My Theme` → `My-Theme`). Restricting the names in `validate` would make valid themes invalid, which the freeze rules out. `package.json` keeps the names exactly as written.
50. **`package --out` defaults to the current folder**, like most build tools, and is created if it doesn't exist. The package is written only after validation succeeds, so a failed run leaves no folder behind.
51. **`package` prints problems to standard error**, unlike `validate`, because its standard output is the result: the path, size and SHA-256, one per line, so a script can read the path from the first line.
52. **Only `package` refuses links.** `validate`, `render` and `dev` on a folder still read through a link in `layouts/`, `components/` or `snippets/` (see 36), so a theme that validates can fail to package with `package.unsafe_path`. Refusing links everywhere would make valid themes invalid.
53. **Duplicate entries are `package.unsafe_path`.** Decision 0005 refuses them but names no code. Two entries with one name mean different tools read different files, which is a path problem, so they share the path code rather than getting a seventh one.
54. **Archive-level problems** (not a zip at all, a file far bigger than the limits allow) use the package's file name as their path, since there is no entry to point at. "Not a zip" is `package.invalid_manifest`: without a readable archive there is no `package.json`.
55. **Folder entries are skipped.** Zip tools add entries like `assets/` with no data; they hold nothing to check, so they are neither listed nor `package.unlisted_entry`. Any other entry must be listed.
56. **50 MB is 50,000,000 bytes**, as written in 0005, not 50 MiB. The count limit, 10,000, includes `package.json`. `package` checks both before writing, so it never writes a package that reading would refuse.
57. **A corrupt entry is `package.hash_mismatch`**: data that can't be decompressed, or whose zip checksum fails, can't match its hash. An entry that holds more than its declared size is `package.too_large`; .NET stops at the declared size and fails the checksum instead, so in practice that case shows as `package.hash_mismatch`. Either way nothing past the declared size is read.
58. **Unknown `package.json` properties are ignored**, like unknown properties elsewhere (see 1), so a later Theme Kit can add one without older ones refusing the package. `packageVersion` is the field for changes older readers must not miss. `package.json`'s `name` and `version` are not compared with `theme.json`'s; the package's theme is checked from `theme.json`.
59. **Packages are read-only, and their folder isn't a theme folder.** `dev` on a package reads no `site.json` or `data.json` unless `--site`/`--data` name one. The MCP server started with a package refuses `scaffold_component`, reads `site` and `data` only when a tool names them, and resolves those paths inside the folder that holds the package.
60. **Only `.optheme` paths are read as packages.** A zip with any other extension is "a file, not a theme folder" (usage error), so a typo can't make the CLI open an unrelated archive.
61. **`package.json` escapes only what JSON requires.** The first writer used .NET's default HTML-safe escaping, which wrote base64's `+` as `+`. That is valid JSON but hard for another implementation to reproduce byte for byte, so it was changed before any package was released. The spec now says how to reproduce the bytes.
62. **A package conformance case pins `themeKit`.** `request.json`'s `package` gives the `themeKit` value to write, so the expected SHA-256 doesn't change with every Theme Kit release. The case also renders from the package, so "check it exactly as packaged" is part of the contract.

## Data schemas (decision 0006)

63. **Existing conformance cases list `data.missing_schema`.** Their themes read lists without schemas, so each `request.json` now expects the warning. Their themes and `expected.html` are unchanged, which shows the freeze rule: an old theme stays valid and gains only a warning. New cases (`package`) carry schemas.
64. **Schemas go into packages with this change**, not later: a package must load exactly as its folder did, and without them a packaged theme would warn where its folder didn't. `package` refusing a missing schema comes separately.
65. **Other files in `data/` are ignored**, like any other file the format doesn't define, and so is a `.schema.json` in a folder below `data/`. They are neither loaded nor packaged.
66. **`maxLength` must be at least 1**, as `maxItems` must in component schemas. Keys that don't apply to a type (`options` on `text`) are ignored, like unknown keys elsewhere (see 1).
67. **A list of objects is one level**, so `photos: list of image` and `rooms: list of { name, size }` are both one level, and each may hold one more `object` or `list`.
68. **`render` checks only `--data`.** It reads no default data file, as before, so its output never changes because a `data.json` happens to sit in the theme folder. `validate`, `dev` and `render_layout` already read a default file, so they check it.
69. **An unreadable default data file isn't an error in `validate`.** The theme folder's `data.json` or `dev/data.json` isn't part of the theme, so `validate` notes on standard error that it wasn't checked and still exits on the theme's own problems. A file named with `--data` that can't be read is `data.invalid_json`, an error.
70. **Sample data problems have no cap.** A large file with a wrong type in every record reports one warning per record; a cap can be added later without changing any code.
71. **`dev/data.json` shows as `data.json#…`.** Data-file paths use the file name only (see 23), so the two default files read alike in problems.
72. **`package` checks sample data too**, as `validate` does, and still writes the package: the data isn't packaged, so it can't make a package invalid.
73. **Snippet arguments are checked too**, not only section arguments: `{% render "card", record: r %}` is how layouts hand a record to a snippet, so leaving it out would miss most reads. A snippet sees only what it is passed; a section also sees its caller's `record` and `records`, as it does when rendering.
74. **A component or snippet used from several places is checked against everything it may be passed.** If one layout passes an `inventory` record and another a `properties` record under the same name, a read must be declared in both schemas.
75. **Names on lists and images are checked, names on simple values aren't.** `records.colour` and `photo.caption` can never hold anything; `record.title.size` and `record.price.foo` are left alone, because Liquid gives strings names of its own.
76. **A variable set by `assign` or `capture` isn't followed** (from that point in the template on), not even `{% assign car = record %}`. Following assignments through branches is more than a warning needs; a loop or an argument is the usual way to name a record.
77. **Only writing a package refuses the two warnings.** Reading a `.optheme` (`validate`, `render`, `dev`, MCP) still reports `data.missing_schema` and `template.undeclared_field` as warnings: `package` can't have written such a package, and a package made by hand is still checked and rendered as before. The refusal keeps each warning's path and message, with the package code.
78. **Tests render in process with a 30 s deadline; process tests keep the shipped 2 s.** In-process tests use `TestEngine` (production limits, 30 s deadline), and deadline tests set a small limit with a template no machine can finish in it, so a slow runner can't fail them. Tests that run the built CLI, dev server or MCP server render tiny pages with the shipped 2 s deadline; changing that would need a production setting, so it waits until one of them actually flakes.
79. **An output in attribute-name position isn't checked.** `template.unquoted_attribute` covers outputs in an unquoted attribute value. An output where an attribute name goes (`<p {{ x }}>`) or inside a tag name could add attributes too, but it isn't the common mistake and isn't flagged yet; if it is, it would be the same error.
80. **`scaffold_schema` takes only plain list names** (letters, digits, `_` and `-`, starting with a letter or digit, at most 64 characters), though `data.source` and schema file names have no rule. The name becomes a file name, and a plain name is safe on every OS; any other list's schema is written by hand. If `data.source` gets a naming rule, this becomes it.

## Listing pages (decision 0008)

81. **`ThemePages.List` leaves out records it can't serve, without saying why** (decision 0008): no key (including one that isn't valid Unicode), a repeated key, a record that isn't an object, or a key no path reaches (empty, `.`, `..`). The renderer can't show those records under their own key either, so a page for them would be wrong. A host that wants to warn about them compares the list with its data. If hosts need the reasons, a later minor version can return them beside the pages.
82. **A layout named `assets` loads and validates but is never served**, because `/assets/…` is the theme's assets, in the dev server and in `ThemePages.List`. A warning for it would be a new problem code, so it waits for a format minor release.
83. **A page that outputs data text that isn't valid Unicode fails with `render.error`.** An escaped lone surrogate (`"\ud800"`) parses, but the value can't be read as text when a template outputs it, so the page fails with `render.error` ("Cannot read incomplete UTF-16 JSON text as string with missing low surrogate."); other pages render. This holds wherever the value is:
    - **In a field other than the key:** that record's own page fails, and so does every list page that outputs the field. `ThemePages.List` still lists the record's page, because only the key decides that (decision 0008), so a host learns of it from the failed render.
    - **In the key:** the record has no page (the key matches nothing), but a list page that outputs the key, such as `{{ record.slug }}` in a loop, still fails.

    `DataChecker` reports both as `data.invalid_field_type` warnings when the list has a data schema. Skipping or replacing the value with U+FFFD when rendering would change what a page renders, so it waits for a decision. Seen with `render` (exit 1) and `dev` (500 with the problem page).
84. **`SiteResolver.Resolve` throws for a site link a host built from JSON with a lone surrogate.** `site.json` read by `SiteLoader` is safe: such a value is refused as `site.invalid_json` ("has a value of the wrong type"). But a host can build a `SiteConfig` from its own parsed `JsonNode`s. Then a `link` field holding an escaped lone surrogate makes `Resolve` throw `InvalidOperationException`, from `TryGetValue<string>` in the link check, and the `site.invalid_link` message would throw too (`ToJsonString`). A text or richtext field built the same way passes `Resolve` and fails the page with `render.error`, as in question 83. Reading links through `JsonText.Read` would report it as `site.invalid_link`; that's a change to site resolution, so it waits for a decision.
