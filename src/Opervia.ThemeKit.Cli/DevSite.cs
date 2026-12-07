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
    private const string HomeLayout = "home";

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".css"] = "text/css; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".txt"] = "text/plain; charset=utf-8",
        [".svg"] = "image/svg+xml",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".avif"] = "image/avif",
        [".ico"] = "image/x-icon",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
    };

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

        string[] segments;
        try
        {
            segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        }
        catch (UriFormatException)
        {
            return NotFound($"The path {path} is not valid.");
        }

        return segments switch
        {
            ["assets", .. var rest] => ServeAsset(rest),
            [] => await RenderAsync(HomeLayout, null),
            [var layout] => await RenderAsync(layout, null),
            [var layout, var key] => await RenderAsync(layout, key),
            _ => NotFound($"No page at {path}."),
        };
    }

    private async Task<DevResponse> RenderAsync(string layout, string? key)
    {
        var check = ThemeCheck.Run(themeRoot);
        if (check.Renderer is not { } renderer)
        {
            return ProblemPage(check.Problems);
        }

        var theme = check.Theme!;
        if (!theme.Layouts.TryGetValue(layout, out var found))
        {
            return NotFound($"The theme has no layout \"{layout}\".", theme);
        }

        var isRecordLayout = found.FrontMatter.Data?.Mode == "record";
        if (isRecordLayout != key is not null)
        {
            return NotFound(isRecordLayout
                ? $"Layout \"{layout}\" shows one record: open /{layout}/<{found.FrontMatter.Data?.Key ?? "key"}>."
                : $"Layout \"{layout}\" is not a record layout: open /{(layout == HomeLayout ? "" : layout)}.", theme);
        }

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
    /// Serves a file under <c>assets/</c> (AGENTS.md §6.4: nothing outside the theme). The request is resolved to a full
    /// path, which must be inside the theme's <c>assets/</c> folder, or it is not found. Before that, <c>.</c> and <c>..</c>
    /// segments, encoded slashes and backslashes, drive letters and NUL are refused; after it, links are.
    /// </summary>
    private DevResponse ServeAsset(string[] segments)
    {
        var assetsRoot = Path.GetFullPath(Path.Combine(themeRoot, "assets"));
        var shown = "/assets/" + string.Join('/', segments);
        if (segments.Length == 0 || segments.Any(s => s is "" or "." or ".." || s.IndexOfAny(['/', '\\', ':', '\0']) >= 0))
        {
            return NotFound($"No asset at {shown}.");
        }

        if (IsPackage)
        {
            // From the package as packaged: re-read and re-checked on every request, like a folder; a refused package serves nothing.
            var read = ThemePackage.ReadFile(themeRoot);
            if (read.Files is not { } files)
            {
                return ProblemPage(read.Problems);
            }

            var entry = "assets/" + string.Join('/', segments);
            return files.Contains(entry)
                ? new DevResponse(200, ContentTypes.GetValueOrDefault(Path.GetExtension(entry), "application/octet-stream"), files[entry])
                : NotFound($"No asset at {shown}.");
        }

        var file = Path.GetFullPath(Path.Combine([assetsRoot, .. segments]));
        if (!IsInside(assetsRoot, file) || !File.Exists(file) || IsLinked(assetsRoot, file))
        {
            return NotFound($"No asset at {shown}.");
        }

        var type = ContentTypes.GetValueOrDefault(Path.GetExtension(file), "application/octet-stream");
        return new DevResponse(200, type, File.ReadAllBytes(file));
    }

    /// <summary>
    /// Whether the full path <paramref name="file"/> is strictly inside the full path <paramref name="root"/>.
    /// Case-insensitive on Windows and macOS, whose file systems are, so a different spelling can't step outside.
    /// </summary>
    private static bool IsInside(string root, string file)
    {
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return file.StartsWith(root + Path.DirectorySeparatorChar, comparison);
    }

    /// <summary>Whether the file, or any folder between it and <paramref name="root"/>, is a symbolic link.</summary>
    private static bool IsLinked(string root, string file)
    {
        if (new FileInfo(file).LinkTarget is not null)
        {
            return true;
        }

        for (var dir = Path.GetDirectoryName(file); dir is not null && dir.Length > root.Length; dir = Path.GetDirectoryName(dir))
        {
            if (new DirectoryInfo(dir).LinkTarget is not null)
            {
                return true;
            }
        }

        return new DirectoryInfo(root).LinkTarget is not null;
    }

    private static DevResponse NotFound(string message, Theme? theme = null)
    {
        var lines = new List<string> { message };
        if (theme is not null)
        {
            lines.Add("Layouts: " + string.Join(", ", theme.Layouts.Values.Select(l => l.FrontMatter.Data?.Mode == "record" ? $"/{l.Name}/<{l.FrontMatter.Data.Key}>" : l.Name == HomeLayout ? "/" : $"/{l.Name}")));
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
