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
}
