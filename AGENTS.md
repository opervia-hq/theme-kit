# Instructions for AI agents — Opervia Theme Kit

Read this whole file before changing anything. If an instruction here conflicts with a request, stop and ask.

## 0. Git: the human commits

- **Never run `git commit`, `git push`, `git tag`, `git rebase`, `git reset`, `git merge` or anything that rewrites history, unless the human explicitly asks in that conversation.**
- **Never set or change Git identity** (`user.name`, `user.email`, signing keys) or add `Co-Authored-By` / attribution lines. Commits are made by the human, under the human's own identity.
- `git status`, `git diff` and `git log` are fine.
- At the end of each slice: stop, summarise what changed, and **suggest** a commit message (conventional format). The human reviews, stages and commits.

## 1. What this repository is

The **Opervia Theme Kit** is the open-source part of Opervia (MIT OR Apache-2.0). It lets a developer build a website theme in **HTML + Liquid**, validate it, and render it **locally for a single site** against a JSON data file, whose lists the theme declares with data schemas (`data/<list>.schema.json`, decision 0006). The kit never fetches data; a host supplies data in the same shape.

Anything beyond one site at a time, and anything that hosts sites, is out of scope for this repository. This repo must work on its own.

## 2. Hard rules

1. **Scope: one site at a time.** Never add code, docs or concepts for managing more than one site (sharing, inheriting or overriding values across sites, comparing sites, rolling changes out to many sites), or for hosting: accounts, tenancy, domains, billing, sign-in, or any network service or network MCP. This repo knows exactly one site at a time. The **only** MCP here is the local theme-authoring server of slice 10.
2. **No proprietary or third-party customer material.** No real company, dealer, agency or customer names, designs, content, URLs or API shapes. Sample data is generic ("Example Motors", `example.com`).
3. **Never read from or copy files outside this repository.**
4. **Dependencies:** allowed now: `Fluid.Core` 3.0.0 (renderer), NUnit (tests), and the .NET 10 BCL; from slice 10, the official MCP C# SDK (`ModelContextProtocol`) in the MCP project only. Anything else needs a short justification in the pull request and an entry in `docs/decisions/`. Do not build in-house what a mature library does well.
5. **Security first.** Templates come from developers but **data comes from untrusted APIs**. Every rule in §6 has a test before it is considered done.
6. **Tests with every change.** `dotnet build` and `dotnet test` must pass with zero warnings treated as errors in `src/`.
7. **One slice at a time** (§8). Stop after each slice and suggest a conventional commit message (`feat:`, `fix:`, `test:`, `docs:`); the human commits (§0).
8. **Fluid stays behind our own interface.** Rendering has its own `ITemplateEngine` (compile, render, template analysis) and its own types; they are internal, shared with the CLI, the MCP server and the tests through `InternalsVisibleTo`. The public API is `ThemeCheck.Run` (which takes `RenderLimits`, not an engine), `SiteLoader`, `SiteResolver.Resolve`, `DataLoader`, `ThemeRenderer.RenderAsync`, their result types, `Problem`, `ProblemSeverity`, `ProblemCodes` and `RenderLimits`, plus for hosts (decision 0007) `ThemeCheck.Run` on a stream, `ThemePackageInfo`, `ThemeAsset`, `ThemeRoutes` and `DataChecker`, and (decision 0008) `ThemePages` and `ThemePage`; `PublicApiTests` pins it. No Fluid type (`FluidValue`, `IFluidTemplate`, `TemplateContext`, Fluid exceptions) appears in a public API, in Format, in the CLI, in the MCP server or in tests outside the Rendering engine's own tests. The conformance suite (slice 8) is the contract any engine must pass, so the engine can be replaced later without touching anything else. Template analysis (which fields and sections a template uses) goes through this interface too, implemented with Fluid's AST visitor.
9. **Do not invent product decisions.** If the spec (§5) doesn't cover something, write the question in `docs/open-questions.md` and pick the simplest option that keeps the format backward compatible.

## 3. Tech stack

- .NET 10 (C# latest, nullable enabled, implicit usings), solution file `Opervia.ThemeKit.slnx`
- `Fluid.Core` 3.0.0 for Liquid
- `System.Text.Json` (+ `System.Text.Json.Nodes`) for all JSON
- NUnit 4 for tests
- CLI: plain argument parsing, no CLI framework; local dev server on `HttpListener` (no ASP.NET dependency)

## 4. Target layout

```text
theme-kit/
├── Opervia.ThemeKit.slnx
├── Directory.Build.props          # net10.0, nullable, TreatWarningsAsErrors for src
├── src/
│   ├── Opervia.ThemeKit.Format/    # models, loading, structural + semantic validation (no Fluid)
│   ├── Opervia.ThemeKit.Rendering/ # Fluid compile + sandboxed render, filters, custom tags
│   ├── Opervia.ThemeKit.Cli/       # `opervia-theme` dotnet tool: init, validate, render, dev
│   └── Opervia.ThemeKit.Mcp/       # local MCP server (stdio), slice 10 only
├── tests/
│   └── Opervia.ThemeKit.Tests/     # unit tests + conformance runner
├── spec/
│   ├── theme-format.md             # the public format specification (versioned)
│   └── conformance/<case>/         # theme/, site.json, data.json, request.json, expected.html
├── templates/starter/              # minimal theme copied by `opervia-theme init` (full example themes live in the separate themes repository, not here)
└── docs/
    ├── decisions/                  # this repo's own decision records
    └── open-questions.md
```

## 5. The theme format (version 1)

### 5.1 Package

```text
<theme>/
├── theme.json                       # design contract (required)
├── layouts/<name>.liquid            # one per page type (at least one)
├── components/<name>/<name>.liquid  # component template
├── components/<name>/<name>.schema.json
├── snippets/<name>.liquid           # partials for {% render %} (optional)
└── assets/                          # theme.css, images, fonts (optional)
```

### 5.2 `theme.json`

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

- Token types: `color` (`#rgb`, `#rrggbb`, `#rrggbbaa`), `length` (number + `px|rem|em|%`), `font` and `choice` (value must be in `options`).
- Every token needs a `default`. Token names: lowercase, dots and hyphens, become CSS variables: `color.primary` → `--color-primary`.

### 5.3 Component schema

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

- `name` must equal the folder name. `variants` non-empty, unique. The first variant is the default.
- Field types: `text`, `richtext`, `number`, `boolean`, `choice` (needs `options`), `link`, `image` (`{url, alt, width, height}`), `color`.

### 5.4 Layouts: JSON front matter declares data

```liquid
---
{ "data": { "source": "inventory", "mode": "list", "pageSize": 24 } }
---
{% theme_styles %}
{% section "hero" %}
<div class="grid">
  {% for record in records %}{% render "vehicle-card", record: record %}{% endfor %}
</div>
```

- Front matter is optional, JSON only, between a first line `---` and the next `---` line.
- `data.mode`: `list` (exposes `records`, capped at `pageSize`) or `record` (exposes `record`, looked up by `data.key`, e.g. `"slug"`).
- JSON front matter is the only way a layout declares data; there is no comment-based form.

### 5.5 Custom tags and filters

| Name | Kind | Behaviour |
|---|---|---|
| `{% section "name" %}` | tag | Renders component `name` with its resolved `variant` and `fields` in a child scope. Unknown component = validation error. |
| `{% theme_styles %}` | tag | Writes `<style>:root{--token: value;…}</style>` from validated token values, followed by `assets/theme.css` if present. |
| `money` | filter | Number → `$12,345` (en-US, no decimals when whole). |
| `number` | filter | Number → `12,345`. |
| `asset_url` | filter | `"logo.png"` → `/assets/logo.png`. |

Component templates (and layouts) see: `site.tokens`, `site.brand`, `records` / `record`, and inside a section `fields` and `variant`.

### 5.6 Resolution for one site

For each section: **site.json value → theme.json `defaults` → component schema default**. Variant: site → theme default → first variant. Tokens: site → theme default. This is the only resolution logic in this repo.

**Keep resolution separate from rendering.** The renderer takes an already-resolved site context (tokens, brand, per-section variant and fields). Single-site resolution lives in its own class (`SiteResolver`). Other hosts must be able to supply their own resolved context without touching the renderer. Do not mention or design for any specific host beyond that.

### 5.7 Local site and data files (for `render` and `dev`)

`site.json`:
```json
{
  "tokens":   { "color.primary": "#0055AA" },
  "brand":    { "logo": { "url": "/assets/logo.png", "alt": "Example Motors", "width": 160, "height": 40 }, "tagline": "Cars for everyone" },
  "sections": { "hero": { "variant": "full-bleed", "fields": { "headline": "Spring sale" } } }
}
```
`data.json`: `{ "inventory": [ { "slug": "2024-example-suv", "year": 2024, "make": "Example", "model": "SUV", "price": 32990 } ] }`

## 6. Sandbox and safety rules (each needs a test)

Fluid is a template engine, not a sandbox; these limits are ours to set. Use `TemplateOptionsBuilder` and build options once (they are immutable and thread-safe; `FluidParser` is shared and thread-safe; `TemplateContext` is per render).

1. **Encode all output** with `HtmlTextEncoder`: it escapes `<`, `>`, `&`, `"` and `'` and writes all other text as UTF-8 (open question 14), with C0 control characters other than tab, line feed and carriage return, U+FFFE, U+FFFF and lone surrogates replaced by U+FFFD. A `<script>` in any data value renders escaped.
2. **Neutralize `raw`**: re-register the `raw` filter so it returns an encoded value. `richtext` and the `markdown` filter write only the Markdown subset's HTML (spec "Rich text", decision 0004); any filter on it gives encoded text again.
3. **Limits**: `WithMaxRecursion(20)`, `WithMaxSteps(100_000)`, `WithMaxOutputSize(5_000_000)`, `WithMaxCollectionSize(10_000)`; template source ≤ 200 KB; per-render `TemplateContext.CancellationToken` deadline of 2 s. An infinite loop fails the render with a clear error, it never hangs the process.
4. **File access**: `TemplateOptions.FileProvider` is an in-memory provider holding only this theme's `snippets/` and component templates. No disk paths, nothing outside the theme.
5. **Model boundary**: render with a dedicated `JsonObject` model (Fluid reads `System.Text.Json.Nodes` directly). Never pass .NET objects with methods or services.
6. **Token values** are validated against their type before `theme_styles` writes them; `</style` can never appear in the output.

Verify every Fluid API you use against the installed package (Fluid 3.0 README, `guide/` pages, or reflection). Custom tags are registered on the parser (`RegisterIdentifierTag`, `RegisterExpressionTag`/`RegisterExpressionBlock`); confirm the exact 3.0 signatures before writing them.

## 7. Validation output

All problems use one shape: `Problem(Path, Code, Message, Severity)`, where `Path` is relative to the theme root (with `:line` for template errors) and `Severity` is `Error` (the default) or `Warning`. Errors fail validation and block rendering; warnings are reported and block nothing. Codes are stable, dotted and documented in `spec/theme-format.md`, e.g. `theme.missing_manifest`, `theme.missing_layouts`, `theme.invalid_json`, `token.invalid_type`, `token.missing_default`, `token.default_not_in_options`, `component.name_mismatch`, `component.missing_template`, `component.missing_schema`, `component.invalid_field_type`, `component.duplicate_variant`, `layout.invalid_front_matter`, `layout.unknown_section`, `template.parse_error`, `site.invalid_token_value`, `site.unknown_section`, `site.invalid_link`.

Warnings, found by template analysis when compiling: `template.unsafe_url` (an output at the start of an `href` or `src` value without `| safe_url` as its last filter) and `template.data_in_style` (an output inside a `style` attribute or `<style>` element; values reach CSS only through tokens and `{% theme_styles %}`).

Render failures are problems too, never engine exceptions, with the rendered template's path: `render.max_steps_exceeded`, `render.max_recursion_exceeded`, `render.max_output_exceeded`, `render.max_collection_exceeded`, `render.timeout`, `render.error` (anything else). Parse errors stay `template.parse_error` with `path:line`.

Links: a `link` field value, and anything passed through the `safe_url` filter, must be relative or use `http`, `https`, `mailto` or `tel` (`UrlRules`). A site value that breaks this is `site.invalid_link`; `safe_url` turns it into `""`.

A full validation is **load + validate + compile**: `ThemeLoader` (unreadable files), `ThemeValidator` (the JSON contract) and `ThemeRenderer.Compile` (Liquid syntax, template size, `{% section %}` references and the two warnings, found by template analysis). None of the three alone is enough.

The CLI prints one problem per line (`path: code: message`, or `path: code: warning: message`) and exits `0` (no errors), `1` (errors), `2` (usage error).

## 8. Work order (one slice at a time; the human commits each)

| # | Slice | Done when |
|---|---|---|
| 1 | Solution skeleton, `Directory.Build.props`, empty projects, CI-ready `dotnet test` | Builds and runs zero tests green |
| 2 | Format models + loader (§5.1–5.4) | Starter theme loads; malformed `theme.json` reports `theme.invalid_json` with path |
| 3 | Semantic validator (§7) | A test per problem code |
| 4 | Renderer: compile, sandbox, `section`, `theme_styles`, filters, resolution (§5.5–5.6, §6) | Every §6 rule has a passing test |
| 5 | CLI `validate` and `render`. `validate` runs load + validate + compile (§7) and prints every problem from all three | `opervia-theme render ./templates/starter --layout home --site site.json --data data.json` writes HTML |
| 6 | Starter theme in `templates/starter` + CLI `init` | `init ./my-theme` then `validate ./my-theme` exits 0 |
| 7 | CLI `dev`: `HttpListener` on `localhost:5555`; `/` → `home`, `/<layout>`, `/<layout>/<key>` for record layouts, `/assets/*`; reload the theme on every request; problems rendered as a readable error page | Editing a template and refreshing shows the change |
| 8 | Conformance: `spec/conformance/` cases + runner test comparing whitespace-normalised HTML | At least 3 cases (list, record, overrides) pass |
| 9 | `spec/theme-format.md` complete; README usage section | Every key, tag, filter and problem code documented |
| 10 | Local MCP server (`Opervia.ThemeKit.Mcp`, stdio). Tools: `validate_theme`, `render_layout`, `explain_problem`, `describe_format`, `scaffold_component`. Thin front door: every tool calls the same Format/Rendering code as the CLI; no logic of its own. Reads and writes only inside the theme folder it is given; no network, no command execution. Verify the SDK's current version and API before writing it, and record the version and MCP protocol revision in `docs/decisions/`. | An MCP client (VS Code or Claude) validates and renders the starter theme; a test proves paths outside the theme folder are refused |

Do not start slice N+1 while slice N has failing tests.

## 9. Definition of done (every slice)

- Builds, all tests pass, no new warnings
- Public behaviour documented in `spec/theme-format.md` when the format changes
- No real customer names or data anywhere
- Nothing outside §2.1's one-site scope crept in
