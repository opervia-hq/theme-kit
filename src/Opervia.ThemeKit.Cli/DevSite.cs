using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Cli;

/// <summary>One HTTP response from the dev server.</summary>
/// <param name="Warnings">Theme and site warnings for a rendered page; they don't stop it, so the server prints them to its console.</param>
internal sealed record DevResponse(int Status, string ContentType, byte[] Body, IReadOnlyList<Problem>? Warnings = null)
{
    public const string Html = "text/html; charset=utf-8";

    public static DevResponse Page(int status, string html) => new(status, Html, Encoding.UTF8.GetBytes(html));
}

/// <summary>
/// The dev server's routes, independent of the HTTP listener. Every request re-reads and re-checks the theme,
/// site and data from disk, so an edit shows on the next refresh.
/// <list type="bullet">
/// <item><c>/</c> renders <c>home</c>; <c>/&lt;layout&gt;</c> renders a layout; <c>/&lt;layout&gt;/&lt;key&gt;</c> renders a record layout.</item>
/// <item><c>/assets/…</c> serves files from the theme's <c>assets/</c> folder only.</item>
/// </list>
/// Any problem (theme, site file, data file or render) is shown as an error page.
/// </summary>
/// <param name="siteUrl">The preview's own origin, e.g. <c>http://localhost:5555</c>: <c>site.url</c> in templates.</param>
internal sealed class DevSite(string themeDirectory, string? siteFile, string? dataFile, string siteUrl)
{
    private readonly string themeRoot = Path.GetFullPath(themeDirectory);

    /// <summary>Serving a <c>.optheme</c> package rather than a theme folder: its site and data files are only the given ones.</summary>
    private bool IsPackage => ThemePackage.IsPackagePath(themeRoot) && File.Exists(themeRoot);

    /// <param name="path">The request's URL path, still percent-encoded, e.g. <c>/vehicle/2024-example-suv</c>.</param>
    public async Task<DevResponse> HandleAsync(string method, string path)
    {
        if (method is not ("GET" or "HEAD"))
        {
            return ErrorPage(405, "Method not allowed", [$"The dev server only answers GET and HEAD, not {method}."]);
        }

        var request = ThemeRoutes.Match(path);
        return request.Kind switch
        {
            ThemeRequestKind.Asset => ServeAsset(request.AssetPath!),
            ThemeRequestKind.Page => await RenderAsync(path),
            _ => NotFound(request.Message!),
        };
    }

    private async Task<DevResponse> RenderAsync(string path)
    {
        var check = ThemeCheck.Run(themeRoot);
        if (check.Renderer is not { } renderer)
        {
            return ProblemPage(check.Problems);
        }

        var theme = check.Theme!;
        var request = ThemeRoutes.Match(path, theme);
        if (request.Kind != ThemeRequestKind.Page)
        {
            return NotFound(request.Message!, theme);
        }

        var (layout, key) = (request.Layout!, request.Key);

        var problems = new List<Problem>();
        var site = SiteConfig.Empty;
        var sitePath = SiteLoader.DefaultFileName;
        if (InputFile(siteFile, SiteLoader.DefaultFileName) is { } siteInput)
        {
            var loaded = SiteLoader.Load(siteInput);
            problems.AddRange(loaded.Problems);
            site = loaded.Site ?? SiteConfig.Empty;
            sitePath = Path.GetFileName(siteInput);
        }

        var resolution = SiteResolver.Resolve(theme, site, sitePath, renderer.SectionIds);
        problems.AddRange(resolution.Problems);

        var data = new JsonObject();
        if ((dataFile ?? (IsPackage ? null : DataLoader.DefaultFile(themeRoot))) is { } dataInput)
        {
            var loaded = DataLoader.Load(dataInput);
            problems.AddRange(loaded.Problems);
            data = loaded.Data ?? data;
            if (loaded.Data is not null)
            {
                problems.AddRange(DataChecker.Check(theme, loaded.Data, Path.GetFileName(dataInput)));
            }
        }

        // Site and data warnings (e.g. site.list_too_long) don't block the page; like theme warnings, they go to the console.
        if (problems.Any(p => p.IsError))
        {
            return ProblemPage(problems);
        }

        try
        {
            var result = await renderer.RenderAsync(layout, resolution.Site with { Url = siteUrl }, data, key);
            return result.Html is { } html
                ? DevResponse.Page(200, html) with { Warnings = [.. check.Warnings, .. problems] }
                : ProblemPage(result.Problems);
        }
        catch (RenderNotFoundException ex)
        {
            return NotFound(ex.Message, theme);
        }
    }

    /// <summary>The given file, or the theme folder's own file of that name when none was given and it exists.</summary>
    private string? InputFile(string? given, string defaultName)
    {
        if (given is not null || IsPackage)
        {
            return given;
        }

        var inTheme = Path.Combine(themeRoot, defaultName);
        return File.Exists(inTheme) ? inTheme : null;
    }

    /// <summary>
    /// Serves a file under <c>assets/</c> (AGENTS.md §6.4: nothing outside the theme), found the way every host finds it
    /// (<see cref="ThemeAssets"/>): only plain path segments, only inside the theme's <c>assets/</c> folder, never a link.
    /// The theme isn't checked first, so an asset still loads while a template has an error.
    /// </summary>
    /// <param name="assetPath">Relative to <c>assets/</c>, already checked by <see cref="ThemeRoutes.Match(string)"/>.</param>
    private DevResponse ServeAsset(string assetPath)
    {
        ThemeAsset? asset;
        if (IsPackage)
        {
            // From the package as packaged: re-read and re-checked on every request, like a folder; a refused package serves nothing.
            var read = ThemePackage.ReadFile(themeRoot);
            if (read.Files is not { } files)
            {
                return ProblemPage(read.Problems);
            }

            asset = ThemeAssets.FromFiles(files, assetPath);
        }
        else
        {
            asset = ThemeAssets.FromFolder(themeRoot, assetPath);
        }

        return asset is null
            ? NotFound($"No asset at /{ThemeAssets.Folder}/{assetPath}.")
            : new DevResponse(200, asset.ContentType, asset.Content.ToArray());
    }

    private static DevResponse NotFound(string message, Theme? theme = null)
    {
        var lines = new List<string> { message };
        if (theme is not null)
        {
            lines.Add("Layouts: " + string.Join(", ", ThemeRoutes.Paths(theme)));
        }

        return ErrorPage(404, "Not found", lines);
    }

    private static DevResponse ProblemPage(IReadOnlyList<Problem> problems)
    {
        var encode = HtmlEncoder.Default;
        var rows = new StringBuilder();
        foreach (var problem in problems)
        {
            rows.Append("<tr><td><code>").Append(encode.Encode(problem.Path)).Append("</code></td><td><code>")
                .Append(encode.Encode(problem.Code)).Append("</code></td><td>").Append(encode.Encode(problem.Message)).Append("</td></tr>\n");
        }

        var title = $"{problems.Count} problem{(problems.Count == 1 ? "" : "s")}";
        return DevResponse.Page(500, Shell(title, $"""
            <p>Fix {(problems.Count == 1 ? "it" : "them")} and refresh.</p>
            <table><thead><tr><th>Path</th><th>Code</th><th>Message</th></tr></thead><tbody>
            {rows}</tbody></table>
            """));
    }

    private static DevResponse ErrorPage(int status, string title, IEnumerable<string> lines) =>
        DevResponse.Page(status, Shell(title, string.Concat(lines.Select(l => $"<p>{HtmlEncoder.Default.Encode(l)}</p>\n"))));

    /// <summary>The dev server's own pages. Every value is HTML-encoded by the callers; nothing here comes from the theme.</summary>
    private static string Shell(string title, string body) => $$"""
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <title>{{HtmlEncoder.Default.Encode(title)}} · opervia-theme dev</title>
        <style>
          body { font: 15px/1.5 system-ui, sans-serif; margin: 2rem; color: #1a1a1a; }
          h1 { font-size: 1.4rem; color: #b00020; }
          table { border-collapse: collapse; width: 100%; }
          th, td { text-align: left; padding: .4rem .6rem; border-bottom: 1px solid #ddd; vertical-align: top; }
          code { font: 13px ui-monospace, monospace; }
        </style>
        </head>
        <body>
        <h1>{{HtmlEncoder.Default.Encode(title)}}</h1>
        {{body}}
        </body>
        </html>
        """;

    /// <summary>Status line text for the log.</summary>
    public static string Reason(int status) => ((HttpStatusCode)status).ToString();
}
