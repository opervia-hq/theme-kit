using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// The one URL rule for <c>link</c> fields and the <c>safe_url</c> filter: a URL is safe when it is relative
/// (<c>/inventory</c>, <c>page?x=1</c>, <c>#top</c>, <c>//cdn.example.com/a</c>) or uses <c>http</c>, <c>https</c>,
/// <c>mailto</c> or <c>tel</c>. Everything else, including <c>javascript:</c> and <c>data:</c>, is refused.
/// </summary>
internal static partial class UrlRules
{
    private static readonly string[] AllowedSchemes = ["http", "https", "mailto", "tel"];

    /// <summary>
    /// A site's origin as a host supplies it for <c>site.url</c>: <c>http</c> or <c>https</c>, a host and an optional
    /// port, nothing else (no path, query, fragment or user name). One trailing <c>/</c> is allowed and dropped;
    /// otherwise <paramref name="origin"/> is the value as given, e.g. <c>https://www.example.com</c>.
    /// </summary>
    public static bool TryGetOrigin(string value, [NotNullWhen(true)] out string? origin)
    {
        origin = null;
        // The pattern admits only ASCII letters, digits and . - [ ] : / so nothing IsSafe refuses can pass it.
        if (!Origin().IsMatch(value) || !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Host.Length == 0)
        {
            return false;
        }

        origin = value.TrimEnd('/');
        return true;
    }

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

    /// <summary>
    /// <c>http(s)://</c>, a host name (ASCII letters, digits, dots and hyphens; an international name in its
    /// <c>xn--</c> form) or a bracketed IPv6 address, an optional port, then at most one <c>/</c>.
    /// </summary>
    [GeneratedRegex(@"\Ahttps?://(?:[a-z0-9.-]+|\[[0-9a-f:.]+\])(?::[0-9]{1,5})?/?\z", RegexOptions.IgnoreCase)]
    private static partial Regex Origin();
}
