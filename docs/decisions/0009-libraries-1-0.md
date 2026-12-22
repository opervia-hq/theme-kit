# 0009: The libraries go 1.0

- **Status:** accepted
- **Date:** 2026-12-22
- **Builds on:** 0007 (public API for hosts), 0008 (listing a theme's pages)

## Context

`Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` have been 0.x since they were first published, so their API
could still change in a minor version while hosts tried it. A host now renders a whole site ahead of time with them
alone: it checks a theme package, resolves a site, checks data, lists every page with its record (`ThemePages.List`,
with `ThemePage.Source` since 0.4.0), renders each one and matches request paths back to pages (`ThemeRoutes.Match`).
That use needed no API outside the one `PublicApiTests` pins, and 0.3.0 and 0.4.0 only added to it.

## Decision

Release both libraries as **1.0.0**, with the same API as 0.4.0, and follow semantic versioning from there:

- **The public API is what `PublicApiTests` pins.** Across 1.x, no public type, member or signature in it is removed or
  changed; a minor version may add to it. Host types keep having no public constructor, so adding a property to one is
  an addition.
- **Behaviour follows the theme format.** A theme that is valid renders the same HTML in every 1.x release (format
  version 1 is frozen). A minor version may add a problem code; one added for something that was valid is a warning.
- **A breaking change is a 2.0.** Removing or changing anything in the pinned API, or a new error for a valid theme,
  waits for a new major version of the libraries.
- **Fluid stays internal** (decision 0001): no Fluid type enters the public API in 1.x, so the template engine can
  still be replaced without a major version.

## Consequences

- `Opervia.ThemeKit.Format` and `Opervia.ThemeKit.Rendering` go to 1.0.0. The CLI and MCP server go to 1.0.4 (they
  depend on the libraries, and the release workflow tags releases by the CLI's version); their behaviour is unchanged.
- The README's stability section, `RELEASING.md`, `SECURITY.md` and the two package READMEs say the libraries follow
  semantic versioning from 1.0, and security fixes go to the latest 1.x release of all four packages.
- Planned additions, such as paginated list layouts in `ThemePages.List` (decision 0007), come in minor versions with
  their own decision records.
