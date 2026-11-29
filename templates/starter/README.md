# Starter theme

A minimal Opervia theme: a home page listing vehicles and a page for each vehicle.

| Path | What it is |
|---|---|
| `theme.json` | The design contract: tokens, brand slots and section defaults. |
| `layouts/home.liquid` | Lists the `inventory` records (`list` mode). |
| `layouts/vehicle.liquid` | Shows one record, looked up by `slug` (`record` mode). |
| `components/hero/` | The hero section: template and schema (variants `split` and `full-bleed`). |
| `snippets/` | Partials used with `{% render %}`: `head`, `header`, `vehicle-card`. |
| `assets/` | `theme.css` and the logo. |
| `site.json`, `data.json` | Sample inputs for rendering. They are not part of the theme. |

```text
opervia-theme validate .
opervia-theme render . --layout home --site site.json --data data.json --out home.html
opervia-theme render . --layout vehicle --key 2024-example-suv --site site.json --data data.json
```
