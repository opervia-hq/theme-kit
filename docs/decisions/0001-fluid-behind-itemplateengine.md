# 0001: Fluid behind `ITemplateEngine`

- **Status:** accepted
- **Date:** 2026-11-29

## Context

AGENTS.md §2.8 requires Fluid to stay behind our own interface so the engine can be replaced, with the conformance suite as the contract. Template analysis (which sections, snippets and variables a template uses) must also go through that interface, implemented with Fluid's AST visitor.

## Decision

- `Opervia.ThemeKit.Rendering` defines `ITemplateEngine` (compile, analyze, render) and plain request and result types. `ThemeRenderer` uses only the interface.
- The Fluid implementation lives in `Opervia.ThemeKit.Rendering.FluidEngine` and is `internal`. `TemplateEngine.Create()` returns it as `ITemplateEngine`.
- Render failures are returned as `Problem`s (`render.*`), never as Fluid exceptions. Fluid reports its limits as `InvalidOperationException`, told apart only by message text. The mapping is in one place, and tests assert each code, so a change in Fluid's messages fails the build's tests rather than going unnoticed.
- `ArchitectureTests` checks that no public type in Format or Rendering exposes a Fluid or Parlot type, that Format and the test assembly don't reference either, and that only the adapter namespace holds Fluid fields or base types.
- Parlot's package adds `global using static Parlot.Fluent.Parsers;` to every project that references it, even transitively. `Directory.Build.targets` removes it.

### Experimental Fluid API: statement locations

Analysis reports the line of each `{% section %}` and `{% render %}`. Fluid 3.0 only provides this through `FluidParserOptions.TrackStatementLocations` and `Statement.SourceOffset`/`SourceLength`, which are marked experimental (`FLUID001`, "subject to change or removal").

We use them anyway, suppressed only in `FluidTemplateEngine.CreateParser` and `FluidTemplateAnalyzer.LineOf`, because:

- `layout.unknown_section` had line numbers before this change, and losing them would make problems harder to find.
- `TemplateReference.Line` is nullable in the interface. If Fluid drops the API, the suppression becomes a build error in two marked places; the fix is to return `null`, and callers already report the path without a line.

## Consequences

- Swapping the engine means writing another `ITemplateEngine` and passing the conformance suite; nothing outside `FluidEngine/` changes.
- When upgrading Fluid, check `FLUID001` and the limit messages first. The render-code tests cover the messages.
