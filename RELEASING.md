# Releasing

Releases are made by a maintainer from a tag. The [release workflow](.github/workflows/release.yml) builds, tests and
packs the four packages and creates a **draft** GitHub release. Nothing reaches nuget.org until a maintainer approves
the workflow's `publish` job. nuget.org has no staging area, and a version pushed there can be unlisted but never
deleted, so that approval is the point of no return.

## Versions

| Package | Command | Versioning |
|---|---|---|
| `Opervia.ThemeKit.Cli` | `opervia-theme` | Semantic versioning from 1.0.0. The release tag is this version. |
| `Opervia.ThemeKit.Mcp` | `opervia-theme-mcp` | Always the same version as the CLI. |
| `Opervia.ThemeKit.Format` | | 0.x until its API is declared stable; a minor version may break it. |
| `Opervia.ThemeKit.Rendering` | | 0.x, as Format. |

Each version is the `<Version>` in the project's `.csproj`. The theme format has its own version (`formatVersion` 1),
which doesn't change with releases. Bump a library's version only when it changed: the workflow skips any version
already on nuget.org.

## One-time setup

1. A nuget.org account that owns the `Opervia.` package ID prefix, and an API key scoped to push `Opervia.ThemeKit.*`.
2. In the repository settings, an environment named `nuget`:
   - required reviewers: the maintainers who may publish;
   - deployment branches and tags: only tags matching `v*`;
   - an environment secret `NUGET_API_KEY` holding the key.

   On a free GitHub plan, required reviewers work only in public repositories.

## Steps

1. **Prepare the release in a pull request.**
   - In `CHANGELOG.md`, rename `## [Unreleased]` to `## [X.Y.Z] - YYYY-MM-DD` and add a new, empty `## [Unreleased]` above it.
   - Set `<Version>` to `X.Y.Z` in `src/Opervia.ThemeKit.Cli` and `src/Opervia.ThemeKit.Mcp`, and bump the libraries if they changed.
   - Merge it once CI passes.

2. **Tag the merge commit on `main`** and push the tag:

   ```text
   git switch main
   git pull
   git tag -a vX.Y.Z -m "Theme Kit X.Y.Z"
   git push origin vX.Y.Z
   ```

   The workflow fails before building if the tag isn't `v` plus the CLI's and MCP server's `<Version>`, or if
   `CHANGELOG.md` has no `## [X.Y.Z]` section. Fix it, delete the tag (`git push origin :vX.Y.Z`, `git tag -d vX.Y.Z`) and tag again.

3. **Check the draft.** When the `build` job is done, the draft release on GitHub has the notes and every `.nupkg` and
   `.snupkg`. On a clean machine with only the .NET 10 SDK:

   ```text
   gh release download vX.Y.Z --repo opervia-hq/theme-kit --pattern "*.nupkg" --dir packages
   dotnet tool install --global Opervia.ThemeKit.Cli --version X.Y.Z --add-source ./packages
   dotnet tool install --global Opervia.ThemeKit.Mcp --version X.Y.Z --add-source ./packages
   opervia-theme init my-theme
   opervia-theme validate my-theme
   opervia-theme dev my-theme
   opervia-theme package my-theme
   ```

   CI already runs the same steps on Linux and Windows (`build/smoke-test.ps1`); this is the check on a real machine.

4. **Promote.** In the workflow run, review the `publish` job's deployment to `nuget` and approve it. The job pushes
   the packages and their symbols to nuget.org, then publishes the GitHub release. If something is wrong, reject it
   instead, delete the draft release and the tag, and start again from step 1.

5. **Confirm.** nuget.org validates and indexes new packages, which can take a while. Then, on a clean machine:

   ```text
   dotnet tool install --global Opervia.ThemeKit.Cli
   opervia-theme help
   ```

## When something goes wrong after publishing

A published version can't be replaced. Unlist it on nuget.org if it must not be used, then fix forward with a patch
release and a `CHANGELOG.md` entry that says what was wrong.
