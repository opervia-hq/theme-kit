using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

/// <summary>The one URL rule behind link fields and <c>safe_url</c>: relative, http(s), mailto: or tel:.</summary>
public class UrlRulesTests
{
    [TestCase("")]
    [TestCase("/")]
    [TestCase("/inventory/2024-example-suv")]
    [TestCase("page?x=1")]
    [TestCase("#top")]
    [TestCase("?q=a:b")]
    [TestCase("a/b:c")]
    [TestCase("//cdn.example.com/logo.svg")]
    [TestCase("http://example.com")]
    [TestCase("https://example.com/a?b=1#c")]
    [TestCase("HTTPS://EXAMPLE.COM")]
    [TestCase("mailto:sales@example.com")]
    [TestCase("tel:+15551234567")]
    public void Safe(string url) => Assert.That(UrlRules.IsSafe(url), Is.True);

    [TestCase("javascript:alert(1)")]
    [TestCase("JavaScript:alert(1)")]
    [TestCase("javascript:%61lert(1)")]
    [TestCase("data:text/html,<script>alert(1)</script>")]
    [TestCase("data:image/svg+xml;base64,PHN2Zz4=")]
    [TestCase("vbscript:msgbox(1)")]
    [TestCase("file:///etc/passwd")]
    [TestCase("blob:https://example.com/123")]
    [TestCase(":relative-looking")]
    [TestCase("java\tscript:alert(1)", TestName = "Unsafe(tab inside the scheme)")]
    [TestCase("java\nscript:alert(1)", TestName = "Unsafe(newline inside the scheme)")]
    [TestCase(" javascript:alert(1)", TestName = "Unsafe(leading space)")]
    [TestCase("\u0001javascript:alert(1)", TestName = "Unsafe(leading control character)")]
    [TestCase("/my page", TestName = "Unsafe(unencoded space)")]
    public void Unsafe(string url) => Assert.That(UrlRules.IsSafe(url), Is.False);

    // Origins for site.url: supplied by a host, so checked before use.

    [TestCase("https://www.example.com", "https://www.example.com")]
    [TestCase("https://www.example.com/", "https://www.example.com", TestName = "Origin(trailing slash is dropped)")]
    [TestCase("http://localhost:5555", "http://localhost:5555")]
    [TestCase("HTTPS://Example.com", "HTTPS://Example.com", TestName = "Origin(kept as given)")]
    [TestCase("http://127.0.0.1:8080/", "http://127.0.0.1:8080")]
    [TestCase("http://[::1]:5555", "http://[::1]:5555")]
    [TestCase("https://xn--bcher-kva.example", "https://xn--bcher-kva.example", TestName = "Origin(international name in xn-- form)")]
    public void Origin(string value, string expected)
    {
        Assert.That(UrlRules.TryGetOrigin(value, out var origin), Is.True);
        Assert.That(origin, Is.EqualTo(expected));
    }

    [TestCase("", TestName = "Not_an_origin(empty)")]
    [TestCase("www.example.com", TestName = "Not_an_origin(no scheme)")]
    [TestCase("//www.example.com", TestName = "Not_an_origin(scheme-relative)")]
    [TestCase("/inventory", TestName = "Not_an_origin(path)")]
    [TestCase("ftp://example.com", TestName = "Not_an_origin(other scheme)")]
    [TestCase("javascript:alert(1)//", TestName = "Not_an_origin(javascript)")]
    [TestCase("https://", TestName = "Not_an_origin(no host)")]
    [TestCase("https://www.example.com/shop", TestName = "Not_an_origin(path after the host)")]
    [TestCase("https://www.example.com//", TestName = "Not_an_origin(two trailing slashes)")]
    [TestCase("https://www.example.com?a=1", TestName = "Not_an_origin(query)")]
    [TestCase("https://www.example.com#top", TestName = "Not_an_origin(fragment)")]
    [TestCase("https://user:pass@www.example.com", TestName = "Not_an_origin(user name)")]
    [TestCase("https://evil.example\\@www.example.com", TestName = "Not_an_origin(backslash)")]
    [TestCase("https://www.example.com\"><script>", TestName = "Not_an_origin(markup)")]
    [TestCase(" https://www.example.com", TestName = "Not_an_origin(leading space)")]
    [TestCase("https://www.example.com\n", TestName = "Not_an_origin(trailing newline)")]
    [TestCase("https://www.example.com/\n", TestName = "Not_an_origin(slash then newline)")]
    [TestCase("https://www.example.com\t", TestName = "Not_an_origin(trailing tab)")]
    [TestCase("https://www.exa mple.com", TestName = "Not_an_origin(space)")]
    [TestCase("https://www.example.com:99999", TestName = "Not_an_origin(port out of range)")]
    [TestCase("https://www.example.com:", TestName = "Not_an_origin(empty port)")]
    [TestCase("https://bücher.example", TestName = "Not_an_origin(international name not in xn-- form)")]
    [TestCase("https://www.example.com%2F", TestName = "Not_an_origin(percent-encoded slash)")]
    public void Not_an_origin(string value)
    {
        Assert.That(UrlRules.TryGetOrigin(value, out var origin), Is.False);
        Assert.That(origin, Is.Null);
    }
}
