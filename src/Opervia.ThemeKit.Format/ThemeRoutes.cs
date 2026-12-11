namespace Opervia.ThemeKit.Format;

/// <summary>What a request path asks for: see <see cref="ThemeRequest.Kind"/>.</summary>
public enum ThemeRequestKind
{
    /// <summary>A page: render <see cref="ThemeRequest.Layout"/>, with <see cref="ThemeRequest.Key"/> for a record layout.</summary>
    Page,

    /// <summary>A file from the theme's <c>assets/</c> folder: <see cref="ThemeRequest.AssetPath"/>.</summary>
    Asset,

    /// <summary>Nothing: answer 404. <see cref="ThemeRequest.Message"/> says why, for a theme developer.</summary>
    NotFound,
}

/// <summary>The result of <see cref="ThemeRoutes.Match(string)"/> or <see cref="ThemeRoutes.Match(string, Theme)"/>.</summary>
public sealed record ThemeRequest
{
    private ThemeRequest(ThemeRequestKind kind, string? layout, string? key, string? assetPath, string? message)
    {
        Kind = kind;
        Layout = layout;
        Key = key;
        AssetPath = assetPath;
        Message = message;
    }

    public ThemeRequestKind Kind { get; }

    /// <summary>For a page: the layout's name, e.g. <c>home</c> for <c>/</c>.</summary>
    public string? Layout { get; }

    /// <summary>For a page of a record layout: the requested key, decoded, e.g. <c>2024-example-suv</c>. Null otherwise.</summary>
    public string? Key { get; }

    /// <summary>For an asset: its path relative to <c>assets/</c>, decoded, with forward slashes, e.g. <c>img/logo.png</c>.</summary>
    public string? AssetPath { get; }

    /// <summary>For not found: why, e.g. <c>The theme has no layout "listings".</c> Meant for a theme developer.</summary>
    public string? Message { get; }

    internal static ThemeRequest Page(string layout, string? key) => new(ThemeRequestKind.Page, layout, key, null, null);

    internal static ThemeRequest Asset(string assetPath) => new(ThemeRequestKind.Asset, null, null, assetPath, null);

    internal static ThemeRequest NotFound(string message) => new(ThemeRequestKind.NotFound, null, null, null, message);
}

/// <summary>
/// The dev server's routes (spec "Dev server"), shared with any host that serves a theme, so a theme answers the same
/// paths everywhere:
/// <list type="bullet">
/// <item><c>/</c>: the <c>home</c> layout.</item>
/// <item><c>/&lt;layout&gt;</c>: a <c>list</c> layout, or a layout without data.</item>
/// <item><c>/&lt;layout&gt;/&lt;key&gt;</c>: a <c>record</c> layout, with the record whose key is <c>&lt;key&gt;</c>.</item>
/// <item><c>/assets/&lt;path&gt;</c>: a file from the theme's <c>assets/</c> folder.</item>
/// </list>
/// Methods, status codes and response bodies are the caller's: the dev server answers <c>GET</c> and <c>HEAD</c> only.
/// </summary>
public static class ThemeRoutes
{
    /// <summary>The layout <c>/</c> renders.</summary>
    public const string HomeLayout = "home";

    /// <summary>
    /// Matches a request path without a theme: pages aren't checked against its layouts yet. An asset path is checked as
    /// the browser sent it: a segment that is <c>.</c> or <c>..</c>, or holds <c>/</c> or <c>\</c> (encoded or not), a colon
    /// or NUL, is not found, even when it would stay inside <c>assets/</c>.
    /// </summary>
    /// <param name="urlPath">The URL's path, still percent-encoded, e.g. <c>/vehicle/2024-example-suv</c>; no query.</param>
    public static ThemeRequest Match(string urlPath)
    {
        ArgumentNullException.ThrowIfNull(urlPath);

        string[] segments;
        try
        {
            segments = urlPath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        }
        catch (UriFormatException)
        {
            return ThemeRequest.NotFound($"The path {urlPath} is not valid.");
        }

        return segments switch
        {
            [ThemeAssets.Folder, .. var rest] => AssetRequest(rest),
            [] => ThemeRequest.Page(HomeLayout, null),
            [var layout] => ThemeRequest.Page(layout, null),
            [var layout, var key] => ThemeRequest.Page(layout, key),
            _ => ThemeRequest.NotFound($"No page at {urlPath}."),
        };
    }

    /// <summary>
    /// Matches a request path against a theme. As <see cref="Match(string)"/>, and a page is not found when the theme has no
    /// such layout, when a record layout has no key, or when a layout that isn't a record layout has one.
    /// </summary>
    /// <param name="urlPath">The URL's path, still percent-encoded; no query.</param>
    /// <param name="theme">The theme, from <c>ThemeCheck.Run</c>.</param>
    public static ThemeRequest Match(string urlPath, Theme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);

        var request = Match(urlPath);
        if (request.Kind != ThemeRequestKind.Page)
        {
            return request;
        }

        var layout = request.Layout!;
        if (!theme.Layouts.TryGetValue(layout, out var found))
        {
            return ThemeRequest.NotFound($"The theme has no layout \"{layout}\".");
        }

        var isRecordLayout = found.FrontMatter.Data?.Mode == "record";
        if (isRecordLayout != request.Key is not null)
        {
            return ThemeRequest.NotFound(isRecordLayout
                ? $"Layout \"{layout}\" shows one record: open /{layout}/<{found.FrontMatter.Data?.Key ?? "key"}>."
                : $"Layout \"{layout}\" is not a record layout: open /{(layout == HomeLayout ? "" : layout)}.");
        }

        return request;
    }

    /// <summary>The paths a theme answers, for a not-found page: <c>/</c>, <c>/listing</c>, <c>/vehicle/&lt;slug&gt;</c>.</summary>
    internal static IEnumerable<string> Paths(Theme theme) =>
        theme.Layouts.Values.Select(l => l.FrontMatter.Data?.Mode == "record"
            ? $"/{l.Name}/<{l.FrontMatter.Data.Key}>"
            : l.Name == HomeLayout ? "/" : $"/{l.Name}");

    /// <summary>A path relative to <c>assets/</c> whose every segment is a plain name.</summary>
    internal static bool IsSafeAssetPath(string? assetPath) =>
        !string.IsNullOrEmpty(assetPath) && assetPath.Split('/').All(IsSafeAssetSegment);

    private static ThemeRequest AssetRequest(string[] segments)
    {
        var shown = $"/{ThemeAssets.Folder}/" + string.Join('/', segments);
        return segments.Length == 0 || !segments.All(IsSafeAssetSegment)
            ? ThemeRequest.NotFound($"No asset at {shown}.")
            : ThemeRequest.Asset(string.Join('/', segments));
    }

    private static bool IsSafeAssetSegment(string segment) =>
        segment is not ("" or "." or "..") && segment.IndexOfAny(['/', '\\', ':', '\0']) < 0;
}
