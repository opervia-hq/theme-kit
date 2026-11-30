namespace Opervia.ThemeKit.Format;

/// <summary>
/// The one URL rule for <c>link</c> fields and the <c>safe_url</c> filter: a URL is safe when it is relative
/// (<c>/inventory</c>, <c>page?x=1</c>, <c>#top</c>, <c>//cdn.example.com/a</c>) or uses <c>http</c>, <c>https</c>,
/// <c>mailto</c> or <c>tel</c>. Everything else, including <c>javascript:</c> and <c>data:</c>, is refused.
/// </summary>
public static class UrlRules
{
    private static readonly string[] AllowedSchemes = ["http", "https", "mailto", "tel"];

    public static bool IsSafe(string url)
    {
        // Browsers drop tabs and newlines inside a URL and trim spaces and control characters around it,
        // so "java\tscript:" would run. A safe URL has none of them; spaces must be written %20.
        foreach (var c in url)
        {
            if (c <= ' ' || c == '\u007f')
            {
                return false;
            }
        }

        var colon = url.IndexOf(':');
        if (colon < 0)
        {
            return true;
        }

        // A ':' after the first '/', '?' or '#' is part of a relative URL, not a scheme: "a/b:c", "?t=1:2".
        var delimiter = url.IndexOfAny(['/', '?', '#']);
        if (delimiter >= 0 && delimiter < colon)
        {
            return true;
        }

        var scheme = url[..colon];
        return AllowedSchemes.Contains(scheme, StringComparer.OrdinalIgnoreCase);
    }
}
