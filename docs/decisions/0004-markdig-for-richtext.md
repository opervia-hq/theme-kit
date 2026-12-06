# 0004: Markdig parses rich text

- **Status:** accepted
- **Date:** 2026-12-06

## Context

Decision 0003 §1 makes `richtext` a Markdown subset and adds a `markdown` filter. Values come from sites and from data APIs, so the subset is a safety boundary: whatever the input, only paragraphs, line breaks, `strong`, `em`, links with a safe URL and one level of lists may come out. AGENTS.md §2.4 asks for a decision record for any new dependency and says not to build in-house what a mature library does well. Markdown parsing is such a thing: CommonMark's rules for emphasis, links, entities and list structure are long and full of edge cases.

## Decision

- **Package:** `Markdig` **1.6.0** (nuget.org, BSD-2-Clause), in `Opervia.ThemeKit.Rendering` only. It has no dependencies on .NET 10, is CommonMark-compliant, widely used and maintained. Nothing outside Rendering sees its types; `MarkdownSubset.ToHtml(string)` is the only entry point.
- **Markdig parses, we write.** Markdig's own HTML renderer is not used. `MarkdownSubset` walks the parsed document and writes only the subset's tags itself; every piece of text goes through `HtmlEncoder.Default`. A node the writer doesn't know is written as its encoded source text, so a new Markdig feature can never add markup.
- **Pipeline:** no extensions; `DisableHtml()`; the thematic break, heading, quote, HTML, fenced and indented code block parsers removed; setext headings off; the code span and autolink inline parsers removed. What those would have parsed is left as text.
- **Links:** the URL (after Markdig decodes entities and escapes) must pass `UrlRules.IsSafe`, the rule `safe_url` uses; otherwise only the link text is written. Titles are dropped. Images are written as their source text.
- **Allow-list check:** after writing, `MarkdownSubset.IsAllowedOutput` removes every allowed tag (exact strings: `<p>`, `<br>`, `<strong>`, `<em>`, `<ul>`, `<ol>` with an optional numeric `start`, `<li>`, `<a href="…">` with no `"`, `<`, `>` in the value, and their closing tags) and requires no `<`, `>` or `"` in what is left. If the check ever fails, the whole input is written as encoded text instead. It is a second line, independent of the writer.
- **Depth limit:** Markdig refuses input nested deeper than its limit by throwing; such input is written as encoded text.
- **Output in templates:** the renderer turns each `richtext` field value into an `HtmlFragment` (only `MarkdownSubset` can make one), and the Fluid adapter writes it without encoding. It is not a Fluid `StringValue` with encoding turned off, because Fluid's string filters keep that flag and `{{ html | append: data }}` would then write `data` unencoded; any filter on rich text returns ordinary, encoded text.

## Alternatives

- **Writing a parser in-house** for the subset: smaller, but every CommonMark edge case (emphasis delimiters, nested brackets, entities in URLs, lazy continuation lines) would be ours to get right, and getting one wrong is a security bug. Rejected per AGENTS.md §2.4.
- **Markdig's HTML renderer plus an HTML sanitizer:** two libraries, and a sanitizer's job is to repair arbitrary HTML, which is harder than never producing it. Rejected.

## Consequences

- One more package to keep up to date in Rendering. When upgrading, run `MarkdownSubsetTests` (subset, outside-the-subset and hostile cases) and the `richtext` conformance case.
- Another engine for this format needs its own Markdown parser producing the same HTML; the conformance case and the spec's [Rich text](../../spec/theme-format.md#rich-text) section define it.
