# Contributing

Thanks for helping. Bug reports, format requests and pull requests are all welcome. For anything larger than a small
fix, open an issue first so we can agree on the approach before you write the code.

Found a security problem? Don't open an issue: see [SECURITY.md](SECURITY.md).

## Build and test

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). For the smoke test, also
[PowerShell 7](https://learn.microsoft.com/powershell/scripting/install/installing-powershell).

```text
dotnet build -warnaserror
dotnet test
pwsh build/smoke-test.ps1
```

- Warnings are errors in `src/`. A pull request must build with none.
- `dotnet test` runs the unit tests and the [conformance suite](spec/theme-format.md#conformance).
- `build/smoke-test.ps1` packs the four packages, installs `opervia-theme` and `opervia-theme-mcp` from them into a
  temporary folder, and runs `init`, `validate`, `package` and one MCP call.
- CI runs all of this on Linux and Windows for every pull request.

The projects:

| Project | What it holds |
|---|---|
| `src/Opervia.ThemeKit.Format` | Theme, site and data models, loading and validation. No template engine. |
| `src/Opervia.ThemeKit.Rendering` | Compiling and rendering in a sandbox. Fluid stays behind an internal `ITemplateEngine`. |
| `src/Opervia.ThemeKit.Cli` | `opervia-theme`. |
| `src/Opervia.ThemeKit.Mcp` | `opervia-theme-mcp`. |
| `tests/Opervia.ThemeKit.Tests` | Unit tests and the conformance runner. |
| `templates/starter` | The theme `opervia-theme init` writes. |

## Rules for changes

- **Tests with every change.** A bug fix comes with a test that fails without it.
- **Security rules need tests.** The renderer handles untrusted data. Any change to encoding, URLs, limits, file access
  or the dev and MCP servers needs a test that proves the rule.
- **One site at a time.** This repository knows one theme and one site. It has no multi-site, hosting or tenancy
  features, and no network services.
- **New dependencies** need a reason in the pull request and a record in `docs/decisions/`. The current ones are Fluid,
  Markdig, the official MCP C# SDK and NUnit.
- **No real names.** Use no real company, brand or customer names, content or URLs, in code, tests or samples. Use
  generic ones such as "Example Motors" and `example.com`.

## Changing the theme format

Theme format version 1 is frozen. A theme that is valid today must stay valid and render the same HTML in every later
release of version 1. So a format change:

1. **Starts as an issue** (use the "Format request" template), and as a question in
   [`docs/open-questions.md`](docs/open-questions.md) when it's still open.
2. **Needs a decision record** in [`docs/decisions/`](docs/decisions/), numbered after the last one, that says what
   changes, why, and why every valid theme still renders the same.
3. **Needs a conformance case** in `spec/conformance/<case>/`: a theme with the exact HTML (or problems) it must give.
   The conformance suite is the contract any renderer must pass.
4. **Updates [`spec/theme-format.md`](spec/theme-format.md)** in the same pull request, including every new problem code.

Within version 1, only additions are possible. A new check on an existing key is a warning, never an error. A change
that would break a valid theme needs a new `formatVersion`.

## Branches, commits and pull requests

- Branch from `main` as `feature/<short-name>` for features, docs and other changes, or `bugfix/<short-name>` for fixes.
- Write commit messages and pull request titles as [Conventional Commits](https://www.conventionalcommits.org):
  `feat:`, `fix:`, `docs:`, `test:`, `ci:`, `build:` or `refactor:`, with `!` for a breaking change (`feat!:`).
- Keep one change per pull request. Pull requests are squash-merged, so the title becomes the commit on `main`.
- Add a line under `## [Unreleased]` in [CHANGELOG.md](CHANGELOG.md) for anything a user would notice.

## Licence

The Theme Kit is dual-licensed under either of [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE). Unless you state
otherwise, any contribution you submit for inclusion is dual-licensed as above, without additional terms or conditions.

## AI agents

If you work with an AI coding agent, point it at [AGENTS.md](AGENTS.md), which holds the same rules in more detail.
