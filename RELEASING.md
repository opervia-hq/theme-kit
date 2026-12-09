# Releasing

Releases are made by a maintainer from a tag. The [release workflow](.github/workflows/release.yml) builds, tests and
packs the four packages and creates a **draft** GitHub release. After a maintainer approves its `publish` job, it
**stages** the packages on nuget.org, using [staged publishing](https://devblogs.microsoft.com/dotnet/nuget-staged-publishing/).
Nothing becomes public from CI. A maintainer promotes the staged group on nuget.org, with two-factor authentication.
A promoted version can be unlisted but never deleted, so promotion is the point of no return.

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

1. A nuget.org account (or organization) that owns the `Opervia.` package ID prefix, with two-factor authentication
   on for every maintainer who may promote.
2. A **staging-only** API key on nuget.org, with the glob `Opervia.ThemeKit.*`. It can stage packages but can't
   publish them, so a leaked key can't put anything on nuget.org.
3. In the repository settings, an environment named `nuget`:
   - required reviewers: the maintainers who may release;
   - deployment branches and tags: only tags matching `v*`;
   - an environment secret `NUGET_API_KEY` holding the staging-only key.

   On a free GitHub plan, required reviewers work only in public repositories.

The `publish` job installs the .NET 11 SDK, which has `dotnet package stage push` (11.0.100 and later). Everything
else builds on .NET 10.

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

3. **Stage.** In the workflow run, review the `publish` job's deployment to `nuget` and approve it.
   `build/stage-packages.ps1` stages each `.nupkg`, and its `.snupkg`, on nuget.org in the group `Opervia.ThemeKit`.
   A version already on nuget.org is skipped, which is the usual case for a library whose version didn't change.
   Nothing is public yet. To stop the release instead, reject the deployment, delete the draft release and the tag, and
   start again from step 1.

4. **Install the staged packages on a clean machine.** nuget.org doesn't serve staged packages for restore, not even
   to their owner. So install the same files from the draft release: the workflow staged exactly these, from the same
   build artifact. On a machine with only the .NET 10 SDK:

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
   If something is wrong, don't promote. Staged packages that are never promoted expire. Fix it and release a new
   version.

5. **Promote.** On nuget.org, signed in with two-factor authentication, open the staging group `Opervia.ThemeKit` and
   choose **Promote group**. Every package in the group must have passed nuget.org's validation first. Promotion is
   not atomic: each package becomes installable on its own, so the four may appear a few minutes apart.

6. **Publish the GitHub release.** Once the packages are on nuget.org, publish the draft:

   ```text
   gh release edit vX.Y.Z --repo opervia-hq/theme-kit --draft=false
   ```

7. **Confirm.** On a clean machine:

   ```text
   dotnet tool install --global Opervia.ThemeKit.Cli
   opervia-theme help
   ```

## When something goes wrong after publishing

A published version can't be replaced. Unlist it on nuget.org if it must not be used, then fix forward with a patch
release and a `CHANGELOG.md` entry that says what was wrong.
