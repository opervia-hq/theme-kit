namespace Opervia.ThemeKit.Format;

/// <summary>
/// <c>layouts/&lt;name&gt;.liquid</c> split into its JSON front matter and Liquid body (spec §5.4).
/// </summary>
/// <param name="Name">File name without extension, e.g. <c>home</c>.</param>
/// <param name="Path">Path relative to the theme root, e.g. <c>layouts/home.liquid</c>.</param>
/// <param name="FrontMatter">Parsed front matter; empty when the layout has none.</param>
/// <param name="Body">The Liquid template after the front matter.</param>
/// <param name="BodyStartLine">1-based line in the file where <paramref name="Body"/> starts, for error positions.</param>
internal sealed record Layout(
    string Name,
    string Path,
    LayoutFrontMatter FrontMatter,
    string Body,
    int BodyStartLine);

internal sealed record LayoutFrontMatter
{
    public static LayoutFrontMatter Empty { get; } = new();

    public LayoutDataSource? Data { get; init; }
}

/// <summary>e.g. <c>{ "source": "inventory", "mode": "list", "pageSize": 24 }</c>.</summary>
internal sealed record LayoutDataSource
{
    public string? Source { get; init; }
    /// <summary><c>list</c> or <c>record</c>; checked by the validator.</summary>
    public string? Mode { get; init; }
    public int? PageSize { get; init; }
    /// <summary>For <c>record</c> mode: the record property to look up by, e.g. <c>slug</c>.</summary>
    public string? Key { get; init; }
}
