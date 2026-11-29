# Open questions

Questions the format spec (AGENTS.md §5) does not answer yet. Each records the simplest option we picked so the format stays backward compatible; change it here and in `spec/theme-format.md` if the answer differs.

## Loader (slice 2)

1. **Line numbers on JSON problems.** §7 says paths carry `:line` for template errors. The loader also appends `:line` to JSON problems when the line is known (`theme.json:4`, `components/hero/hero.schema.json:3`), and front-matter JSON lines are counted from the top of the layout file.
2. **Invalid JSON in a component schema.** §7 has no `component.invalid_json`. The loader reports `theme.invalid_json` with the schema's path.
3. **Strict JSON.** Comments, trailing commas and duplicate property names are rejected as invalid JSON. Allowing them later is backward compatible; forbidding them later would not be.
4. **Unknown properties are ignored** in `theme.json`, schemas and front matter, so newer themes still load in older tools. Should the validator warn about them?
5. **Wrong value types** (e.g. `"tokens": []`, `"pageSize": "ten"`, `"tokens": null`) are reported as `theme.invalid_json` (or `layout.invalid_front_matter` in front matter), not with a more specific code.
6. **Empty front matter** (`---` immediately followed by `---`) is `layout.invalid_front_matter`, since an empty string is not JSON. Should it mean "no front matter"?
7. **A layout with broken front matter is left out** of the loaded theme rather than loaded without data.
8. **No codes yet for:** a component folder without `<name>.schema.json`, and a theme with no layouts (§5.1 requires at least one). To be settled in slice 3.
