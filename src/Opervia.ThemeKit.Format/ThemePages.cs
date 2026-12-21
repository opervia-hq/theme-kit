using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary>One page a theme serves for given data: see <see cref="ThemePages.List"/>.</summary>
public sealed record ThemePage
{
    private ThemePage(string layout, string? source, string? key, string path, int? recordIndex)
    {
        Layout = layout;
        Source = source;
        Key = key;
        Path = path;
        RecordIndex = recordIndex;
    }

    /// <summary>The layout that renders the page, e.g. <c>home</c>.</summary>
    public string Layout { get; }

    /// <summary>
    /// The data list the layout reads, its front matter's <c>data.source</c>, e.g. <c>inventory</c>: for a record page, the list
    /// <see cref="RecordIndex"/> counts in. Null for a layout without data.
    /// </summary>
    public string? Source { get; }

    /// <summary>For a record page: the record's key, written as text by the record key rule, e.g. <c>2024-example-suv</c>. Null otherwise.</summary>
    public string? Key { get; }

    /// <summary>
    /// The page's URL path, percent-encoded, e.g. <c>/</c>, <c>/listing</c> or <c>/vehicle/2024-example-suv</c>.
    /// <see cref="ThemeRoutes.Match(string, Theme)"/> matches it back to <see cref="Layout"/> and <see cref="Key"/>.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// For a record page: the index, in the layout's <c>data.source</c> list, of the record the page shows. Null otherwise.
    /// </summary>
    public int? RecordIndex { get; }

    internal static ThemePage Of(string layout, string? source, string path) => new(layout, source, null, path, null);

    internal static ThemePage Record(string layout, string source, string key, string path, int recordIndex) => new(layout, source, key, path, recordIndex);
}

/// <summary>
/// The pages a theme serves for given data, at the paths <see cref="ThemeRoutes"/> answers, so a host can render every
/// page ahead of time without writing the routes or the record key rule again (decision 0008).
/// </summary>
public static class ThemePages
{
    /// <summary>
    /// Lists every page the theme serves for <paramref name="data"/>, in layout name order (ordinal), and record pages in
    /// list order:
    /// <list type="bullet">
    /// <item><c>/</c> for <c>home</c>, and <c>/&lt;layout&gt;</c> for every other <c>list</c> layout or layout without data.
    /// These are listed even when the data lacks the layout's list; rendering such a page then fails, as it does in the dev
    /// server.</item>
    /// <item><c>/&lt;layout&gt;/&lt;key&gt;</c> for every record of a <c>record</c> layout that the renderer would show for
    /// that key: the first record with each key, as the record key rule finds it.</item>
    /// </list>
    /// A record gets no page when its key matches nothing (missing, null, an object, an array, a number too long to write,
    /// or a string that isn't valid UTF-16, such as a lone surrogate), when an earlier record has the same key, when it
    /// isn't an object, or when no path can reach it: an empty key, or a key that is <c>.</c> or <c>..</c>. Other values in
    /// a record aren't looked at, so a record page is listed even if rendering it then fails. A layout named <c>assets</c>
    /// gets no pages, because <c>/assets/…</c> is the theme's assets.
    /// </summary>
    /// <param name="theme">The theme, from <c>ThemeCheck.Run</c>.</param>
    /// <param name="data">The data the pages render, in the theme's shape; null for none.</param>
    public static IReadOnlyList<ThemePage> List(Theme theme, JsonObject? data)
    {
        ArgumentNullException.ThrowIfNull(theme);

        var pages = new List<ThemePage>();
        foreach (var layout in theme.Layouts.Values.OrderBy(l => l.Name, StringComparer.Ordinal))
        {
            if (!IsReachableSegment(layout.Name) || layout.Name == ThemeAssets.Folder)
            {
                continue;
            }

            if (layout.FrontMatter.Data is not { Mode: "record" } declared)
            {
                pages.Add(ThemePage.Of(layout.Name, layout.FrontMatter.Data?.Source, layout.Name == ThemeRoutes.HomeLayout ? "/" : "/" + Uri.EscapeDataString(layout.Name)));
                continue;
            }

            if (declared.Source is not { } source || data?[source] is not JsonArray records)
            {
                continue;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < records.Count; index++)
            {
                // The renderer looks only at objects, and shows the first whose key matches (RecordKey.Matches).
                if (records[index] is not JsonObject record
                    || RecordKey.Text(record[declared.Key ?? ""]) is not { } key
                    || !seen.Add(key)
                    || !IsReachableSegment(key))
                {
                    continue;
                }

                var path = $"/{Uri.EscapeDataString(layout.Name)}/{Uri.EscapeDataString(key)}";
                pages.Add(ThemePage.Record(layout.Name, source, key, path, index));
            }
        }

        return pages;
    }

    /// <summary>
    /// A layout name or key that one encoded path segment can carry: not empty (the segment would vanish), not <c>.</c> or
    /// <c>..</c> (clients and servers remove those segments), and valid UTF-16, so it can be percent-encoded as UTF-8.
    /// <see cref="RecordKey.Text"/> already gives null for a key that isn't valid UTF-16; a layout name is checked here.
    /// </summary>
    private static bool IsReachableSegment(string segment) =>
        segment is not ("" or "." or "..") && JsonText.IsValidUtf16(segment);
}
