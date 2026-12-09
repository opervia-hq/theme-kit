<!-- Title as a Conventional Commit, e.g. "feat: add the slug filter" or "fix: keep tabs in rich text". -->

## What and why



## Checklist

- [ ] Tests cover the change (a bug fix has a test that fails without it).
- [ ] `dotnet build -warnaserror` and `dotnet test` pass.
- [ ] A line under `## [Unreleased]` in `CHANGELOG.md`, if a user would notice the change.
- [ ] For a format change: a decision record in `docs/decisions/`, a conformance case, and `spec/theme-format.md` updated.
- [ ] No new dependency, or the reason is given here and recorded in `docs/decisions/`.
- [ ] No real company, brand or customer names, content or URLs.