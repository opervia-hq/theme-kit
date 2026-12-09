# opervia-theme

The command-line tool of the [Opervia Theme Kit](https://github.com/opervia-hq/theme-kit): build website themes in plain HTML and Liquid, declare the
data they read, and check and preview them locally against JSON files.

```text
dotnet tool install --global Opervia.ThemeKit.Cli

opervia-theme init my-theme        # a starter theme with sample site.json and data.json
opervia-theme validate my-theme    # every problem, one per line, with file and line
opervia-theme dev my-theme         # preview at http://localhost:5555/, re-read on every request
opervia-theme package my-theme     # check it, then write my-theme-0.1.0.optheme
```

`render` writes one page to a file. `opervia-theme help` lists every command and option. Exit codes: `0` no errors
(warnings allowed), `1` errors, `2` usage error.

Requires the .NET 10 runtime. Theme format version 1 is frozen: a theme valid today stays valid and renders the same
in every 1.x release.

- [Theme format specification](https://github.com/opervia-hq/theme-kit/blob/main/spec/theme-format.md)
- [Example themes](https://github.com/opervia-hq/themes)
- Licence: MIT OR Apache-2.0