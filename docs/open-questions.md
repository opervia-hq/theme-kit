# Open questions

Questions the format spec (AGENTS.md §5) does not answer yet. Each records the simplest option we picked so the format stays backward compatible. Settled behaviour and every problem code are documented in [`spec/theme-format.md`](../spec/theme-format.md).

1. **Unknown properties are ignored** in `theme.json`, schemas and front matter. Should the validator warn about likely typos instead?
2. **Empty front matter** (`---` immediately followed by `---`) is `layout.invalid_front_matter`, since an empty string is not JSON. Should it mean "no front matter"?
3. **A layout with broken front matter is left out** of the loaded theme rather than loaded without data.
4. **Allowed characters for `font` and `choice` token values** are letters, digits, spaces, commas, hyphens and underscores, so the values are safe to write into CSS. Font names with quotes, periods or non-ASCII letters are rejected. Widen if real fonts need it.
5. **`length` tokens are non-negative.** Negative lengths (e.g. `-1px`) are rejected.
6. **Brand field types are not checked.** §5.2 shows `image` and `text` but doesn't list the allowed types.
7. **Field defaults are not checked against their field type** (e.g. a `number` field with `"default": "ten"`), and `defaults.<section>.fields` names are not checked against the schema.
8. **`{% section %}` checks run on layouts only**, by text match. A section tag in a component or snippet, or one inside `{% comment %}`/`{% raw %}`, is not treated specially; the renderer will be the authority once it exists.
