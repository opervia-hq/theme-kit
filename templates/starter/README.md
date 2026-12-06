# Starter theme

A minimal Opervia theme: a home page listing vehicles and a page for each vehicle.

| Path | What it is |
|---|---|
| `theme.json` | The design contract: tokens, brand slots and section defaults (`defaults.site-nav` applies to every nav placement; `defaults.footer-nav` only to the footer one). |
| `layouts/home.liquid` | Lists the `inventory` records (`list` mode). |
| `layouts/vehicle.liquid` | Shows one record, looked up by `slug` (`record` mode). |
| `components/hero/` | The hero section: template and schema (variants `split` and `full-bleed`). `intro` is a `richtext` field (a Markdown subset). |
| `components/site-nav/` | A list of links (a `list` field). Both layouts place it twice, with the section ids `main-nav` and `footer-nav`, so each placement has its own links. |
| `snippets/` | Partials used with `{% render %}`: `head`, `header`, `vehicle-card`. |
| `assets/` | `theme.css` and the logo. |
| `site.json`, `data.json` | Sample inputs for rendering. They are not part of the theme. |

```text
opervia-theme validate .
opervia-theme render . --layout home --site site.json --data data.json --out home.html
opervia-theme render . --layout vehicle --key 2024-example-suv --site site.json --data data.json
```
