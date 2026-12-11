# Opervia.ThemeKit.Rendering

Sandboxed rendering of Opervia themes for one site, from the [Opervia Theme Kit](https://github.com/opervia-hq/theme-kit). Templates are Liquid; data
is untrusted: every output is HTML-encoded, unsafe URLs are refused, and every render is limited in time, work and
output size (`RenderLimits`).

```csharp
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

var check = ThemeCheck.Run("my-theme");                 // load, validate and compile; also takes a .optheme
if (check.Renderer is not { } renderer)
{
    foreach (var problem in check.Errors) Console.WriteLine(problem);
    return;
}

var site = SiteLoader.Load("my-theme/site.json").Site!;
var data = DataLoader.Load("my-theme/data.json").Data;
var resolved = SiteResolver.Resolve(check.Theme!, site, sectionIds: renderer.SectionIds);

var page = await renderer.RenderAsync("home", resolved.Site, data);
Console.WriteLine(page.Html ?? string.Join('\n', page.Problems));
```

A host that keeps packages in its own storage checks one from a stream, and serves the theme's routes and assets as
`opervia-theme dev` does:

```csharp
await using var stream = OpenPackage();                 // any stream: a file, a blob, a request body
var check = ThemeCheck.Run(stream, "my-theme-1.0.0.optheme");
var info = check.Package;                               // name, version, format version, from package.json

var request = ThemeRoutes.Match("/vehicle/2024-example-suv", check.Theme!);
// request.Kind: Page (Layout, Key), Asset (AssetPath: use check.FindAsset) or NotFound (Message)
```

**Version 0.x:** the library API may change between minor versions until 1.0. The theme format itself is frozen at
version 1, and the `opervia-theme` CLI and MCP server are stable across 1.x.

- [Theme format specification](https://github.com/opervia-hq/theme-kit/blob/main/spec/theme-format.md)
- Licence: MIT OR Apache-2.0