# 0002: Local MCP server on the official C# SDK

- **Status:** accepted
- **Date:** 2026-11-30

## Context

AGENTS.md §8, slice 10 asks for a local MCP server (`Opervia.ThemeKit.Mcp`, stdio) with five tools: `validate_theme`, `render_layout`, `explain_problem`, `describe_format`, `scaffold_component`. It must be a thin front door over the same Format and Rendering code as the CLI, read and write only inside the theme folder it is given, and use no network and run no commands. §2.4 allows the official MCP C# SDK in this project only, and asks for its version and the MCP protocol revision to be recorded here.

## Decision

### SDK and protocol

- **Package:** `ModelContextProtocol.Core` **2.4.0** (nuget.org, owner `ModelContextProtocol`), the current release when this was written. It is the official SDK's core package: server, stdio transport, tool attributes and protocol types. The `ModelContextProtocol` package adds hosting and dependency-injection glue (`Microsoft.Extensions.Hosting`) that a single stdio server doesn't need, so we leave it out and build the server directly with `McpServer.Create` and `StdioServerTransport`.
- **Protocol revisions:** SDK 2.4.0 supports `2024-11-05`, `2025-03-26`, `2025-06-18`, `2025-11-25` and `2026-07-28`. Revisions up to `2025-11-25` use the `initialize` handshake; `2026-07-28` carries the version on each request instead. The tests negotiate **`2025-11-25`**, the newest revision with the handshake, which is what current VS Code and Claude clients use. The SDK handles negotiation; the server sets no version of its own.
- **Tests never reference the SDK.** They start the built server and speak newline-delimited JSON-RPC to it over stdio (`tests/Opervia.ThemeKit.Tests/Mcp/McpServerProcess.cs`), so they check exactly what any MCP client sees, and the test project stays free of the SDK.

### One theme folder per server

- The server is started as `opervia-theme-mcp <theme-folder>` and serves that folder only. Tools take no theme path; the paths they accept (`site`, `data`) are relative to the folder.
- `ThemeFolder.Resolve` refuses, as a tool error and before anything is read: absolute and rooted paths, any path that ends up outside the folder (`..`, `..\`, `a/../../x`), empty paths and NUL, and any path through a link (symbolic link or junction), even one that stays inside, because a link's target can change. `scaffold_component` also goes through it, and its names must be plain (`ComponentScaffold.IsValidName`), so a name can't contain a path at all. It never overwrites.
- The reasoning is the dev server's (spec "Dev server", open question 29): the simplest rule that can't be tricked.

### Thin front door

- `validate_theme` is `ThemeCheck.Run`. `render_layout` is the CLI's sequence: `ThemeCheck` → `SiteLoader` → `SiteResolver` → `DataLoader` → `ThemeRenderer.RenderAsync`, with the dev server's defaults for site and data (the theme folder's own `site.json` and `data.json` when present).
- `describe_format` and `explain_problem` read `spec/theme-format.md`, embedded in the Format assembly (`FormatSpec`), so the server answers with the repository's text and `SpecTests` keeps that text complete. Nothing in the server restates the spec.
- `scaffold_component` writes the files `ComponentScaffold` (Format) produces. They validate with no problems and no warnings (tested).

### Results

- Every tool returns structured content (with an output schema) and the same JSON as text, for clients that read only text. Problems carry `path`, `code`, `severity`, `message` and the CLI's one-line `text`.
- Results are serialized without escaping `<`, `>`, `&`, quotes and backticks (`JavaScriptEncoder.UnsafeRelaxedJsonEscaping`). They are only ever read inside a JSON-RPC message, never embedded in HTML, and a rendered page escaped as `<…` would be unreadable to a model. The outer message is still encoded by the transport.
- Tool annotations: all five are `openWorld: false` and `destructive: false`; all but `scaffold_component` are `readOnly`.

### No network, no commands

The server's own assembly references neither `System.Net.*` nor `System.Diagnostics.Process`, and the tests check this by reading its metadata. The SDK core package itself references both (for its HTTP and client-side stdio transports); the server never uses those types.

## Consequences

- Each theme needs its own server entry in the client's configuration. That matches the rest of this repository, which knows one site and one theme at a time.
- When upgrading the SDK, re-check the supported revisions and run the MCP tests; they speak the protocol directly, so a change in the wire format fails them.
- Theme files themselves are read by `ThemeLoader`, which follows links inside `layouts/`, `components/` and `snippets/` (open question 36).
