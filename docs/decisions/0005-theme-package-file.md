# 0005: The theme package file (`.optheme`)

- **Status:** accepted
- **Date:** 2026-12-07

## Context

ADR 0006 in the product docs lists a CLI `package` command. A package is how a validated theme leaves a developer's machine:
it is the file the hosted product accepts. Its format is a public contract alongside `theme.json`, so it is fixed before the
first public release.

## Decision

### File

- A standard zip archive named `<name>-<version>.optheme`, from `theme.json`'s `name` and `version`.
- Entries use forward slashes, are relative to the theme root, and are stored or deflated (no other compression methods).
- At the root, `package.json`:

```json
{
  "packageVersion": 1,
  "name": "automobile",
  "version": "1.2.0",
  "formatVersion": 1,
  "themeKit": "1.0.0",
  "files": { "theme.json": "sha256-…", "layouts/home.liquid": "sha256-…" }
}
```

  `files` lists every other entry with its SHA-256 (base64, prefixed `sha256-`), sorted by path. `package.json` lists no hash of itself.

### Contents

- Only what the format defines: `theme.json`, `layouts/`, `components/`, `snippets/`, `assets/` (only the files the format counts,
  e.g. `.liquid` directly inside `layouts/` and `snippets/`).
- Never included: `dev/`, `site.json`, `data*.json`, READMEs and any other file in the theme folder.
- Never included, and refused if met: symbolic links and junctions, paths leaving the theme folder.

### Guarantees

- `package` validates first. Any error: no file is written, the problems are printed, exit 1. Warnings are printed and the package is written.
- Reproducible: the same theme gives a byte-identical file (entries sorted by path, fixed timestamp 1980-01-01, no extra fields,
  no file attributes, fixed compression level). The package's own SHA-256 identifies a release.
- `validate`, `render` and `dev` accept a `.optheme` path wherever they accept a theme folder, and check it exactly as packaged.
  Reading a package refuses: a missing or invalid `package.json`, an entry whose hash doesn't match, an entry not listed, a listed file that is missing,
  absolute paths or `..` segments, duplicate entries, and more than 10,000 entries or 50 MB uncompressed (zip-bomb limit).

### CLI

```text
opervia-theme package <theme> [--out <folder>]
```

Prints the file path, its size and its SHA-256. Exit codes as `validate`: 0 written, 1 errors, 2 usage.

### Problem codes

- `package.invalid_manifest`, `package.hash_mismatch`, `package.unlisted_entry`, `package.missing_entry`,
  `package.unsafe_path`, `package.too_large`: errors when reading a package, path = the entry.

## Consequences

- The spec gets a "Theme package" section; conformance gets a case that packages a theme and checks its expected SHA-256.
- The MCP server needs no new tool for now; it can validate a `.optheme` path as a theme.
- The hosted product accepts exactly this file (ADR 0006 rule 2: local and hosted must agree).
