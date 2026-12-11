# 0007: Public API for hosts

- **Status:** accepted
- **Date:** 2026-12-11
- **Amends:** 0006 (the public API reduction)

## Context

Decision 0006 cut the public API down to checking a theme folder or `.optheme` path, loading site values and data,
resolving one site and rendering. A host that serves a theme needs a few more things the CLI and the dev server already do
internally:

1. **Check a package it holds in memory.** A host keeps packages in its own storage, not as files on disk.
2. **Know what a package says it is.** `package.json` has the theme's name and version, its format version and the tool
   that wrote it. A host records a version from it.
3. **Serve the theme's assets** with the dev server's path rules and content types.
4. **Answer the dev server's routes:** `/`, `/<layout>`, `/<layout>/<key>`, `/assets/<path>`. Today these exist only
   inside the dev server, so a host would have to copy them, and a theme could answer different paths on a host than in
   `opervia-theme dev`.
5. **Check data against the theme's data schemas** (decision 0006), as `opervia-theme validate --data` and `dev` do.

The theme format doesn't change: no new keys, tags, filters or problem codes, and no conformance case changes.

## Decision

Make these public, in `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` 0.2.0:

| Need | API |
|---|---|
| 1 | `ThemeCheck.Run(Stream package, string packageName, RenderLimits? limits = null)` |
| 2 | `ThemeCheckResult.Package`, a `ThemePackageInfo` |
| 3 | `ThemeCheckResult.FindAsset(string assetPath)`, a `ThemeAsset` (path, content type, bytes) |
| 4 | `ThemeRoutes.Match(string urlPath)` and `ThemeRoutes.Match(string urlPath, Theme theme)`, a `ThemeRequest` |
| 5 | `DataChecker.Check(Theme theme, JsonObject data, string fileName = "data.json")` |

- **One implementation.** The dev server uses `ThemeRoutes` and the same asset lookup, so the dev server and every host
  answer the same paths, refuse the same asset paths and send the same content types.
- **The kit makes these types; a host only reads them.** `ThemeAsset`, `ThemePackageInfo`, `ThemeRequest` and
  `ThemeCheckResult` have no public constructors, so properties can be added in a minor version.
- **Routing stays HTTP-free.** `ThemeRoutes` takes a percent-encoded path and returns what it asks for: a page (layout and
  key), an asset path, or not found with a message for a theme developer. Methods, status codes and response bodies stay
  the caller's. Nothing about hosts, domains or tenancy enters the kit (AGENTS.md §2.1).
- **Asset paths are checked twice.** `ThemeRoutes.Match` refuses an asset path with an empty, `.` or `..` segment, or a
  segment holding `/` or `\` (encoded or not), a colon or NUL. `FindAsset` repeats the check, so a host that builds an
  asset path some other way can't step outside `assets/`. A theme folder's asset must also resolve inside `assets/` and
  never through a link, as in the dev server.
- **A stream that can't seek** is copied into memory first; the package size limits (decision 0005) apply as for a file.

## Consequences

- `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` go to 0.2.0 (additions only). The CLI and MCP server go to
  1.0.1: they change only internally, plus a usage message fix.
- `PublicApiTests` pins the new types and the two `ThemeCheck.Run` overloads.
- Pagination (a `page` in the route) is not part of this: it needs an additive format change, planned with forms for
  Theme Kit 1.1.
