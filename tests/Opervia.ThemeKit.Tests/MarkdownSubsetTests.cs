using Opervia.ThemeKit.Rendering.Markdown;

namespace Opervia.ThemeKit.Tests;

/// <summary>The Markdown subset for <c>richtext</c> and the <c>markdown</c> filter (docs/decisions/0003 §1, 0004).</summary>
public class MarkdownSubsetTests
{
    // What the subset writes.

    [TestCase("Hello **world** and *you*", "<p>Hello <strong>world</strong> and <em>you</em></p>", TestName = "Subset(strong and em)")]
    [TestCase("_em_ and __strong__", "<p><em>em</em> and <strong>strong</strong></p>", TestName = "Subset(underscore emphasis)")]
    [TestCase("***both***", "<p><em><strong>both</strong></em></p>", TestName = "Subset(strong inside em)")]
    [TestCase("line one\nline two", "<p>line one<br>line two</p>", TestName = "Subset(a newline is a line break)")]
    [TestCase("a  \nb", "<p>a<br>b</p>", TestName = "Subset(hard break with spaces)")]
    [TestCase("a\\\nb", "<p>a<br>b</p>", TestName = "Subset(hard break with backslash)")]
    [TestCase("para one\n\npara two", "<p>para one</p><p>para two</p>", TestName = "Subset(paragraphs)")]
    [TestCase("- a\n- b", "<ul><li>a</li><li>b</li></ul>", TestName = "Subset(bullet list)")]
    [TestCase("1. a\n2. b", "<ol><li>a</li><li>b</li></ol>", TestName = "Subset(numbered list)")]
    [TestCase("3. a\n4. b", "<ol start=\"3\"><li>a</li><li>b</li></ol>", TestName = "Subset(numbered list with a start)")]
    [TestCase("007. a", "<ol start=\"7\"><li>a</li></ol>", TestName = "Subset(start without leading zeros)")]
    [TestCase("0. a", "<ol start=\"0\"><li>a</li></ol>", TestName = "Subset(start zero)")]
    [TestCase("- a\n\n- b", "<ul><li><p>a</p></li><li><p>b</p></li></ul>", TestName = "Subset(loose list)")]
    [TestCase("- a\n  - nested\n  - two\n- b", "<ul><li>a<br>- nested<br>- two</li><li>b</li></ul>", TestName = "Subset(nested list is text)")]
    [TestCase("- [x](javascript:1)\n- **b**", "<ul><li>x</li><li><strong>b</strong></li></ul>", TestName = "Subset(inlines in items)")]
    [TestCase("[site](https://www.example.com/a?b=1&c=2)", "<p><a href=\"https://www.example.com/a?b=1&amp;c=2\">site</a></p>", TestName = "Subset(link)")]
    [TestCase("[x](/inventory \"title\")", "<p><a href=\"/inventory\">x</a></p>", TestName = "Subset(link title is dropped)")]
    [TestCase("[x](mailto:sales@example.com)", "<p><a href=\"mailto:sales@example.com\">x</a></p>", TestName = "Subset(mailto link)")]
    [TestCase("[ref]\n\n[ref]: https://www.example.com", "<p><a href=\"https://www.example.com\">ref</a></p>", TestName = "Subset(reference link)")]
    [TestCase("café & ü", "<p>caf&#xE9; &amp; &#xFC;</p>", TestName = "Subset(text is encoded)")]
    [TestCase("&amp; &copy; &lt;", "<p>&amp; &#xA9; &lt;</p>", TestName = "Subset(entities stay text)")]
    [TestCase("\"quoted\" 'single'", "<p>&quot;quoted&quot; &#x27;single&#x27;</p>", TestName = "Subset(quotes are encoded)")]
    [TestCase("", "", TestName = "Subset(empty)")]
    [TestCase("  \n ", "", TestName = "Subset(blank)")]
    public void Subset(string markdown, string expected) =>
        Assert.That(MarkdownSubset.ToHtml(markdown), Is.EqualTo(expected));

    // Everything outside the subset is text.

    [TestCase("# Heading", "<p># Heading</p>", TestName = "Outside(heading)")]
    [TestCase("Title\n=====", "<p>Title<br>=====</p>", TestName = "Outside(setext heading)")]
    [TestCase("> quote", "<p>&gt; quote</p>", TestName = "Outside(block quote)")]
    [TestCase("---", "<p>---</p>", TestName = "Outside(thematic break)")]
    [TestCase("`code`", "<p>`code`</p>", TestName = "Outside(inline code)")]
    [TestCase("```\ncode\n```", "<p>```<br>code<br>```</p>", TestName = "Outside(fenced code)")]
    [TestCase("    indented", "<p>indented</p>", TestName = "Outside(indented code)")]
    [TestCase("![alt](https://www.example.com/a.png)", "<p>![alt](https://www.example.com/a.png)</p>", TestName = "Outside(image)")]
    [TestCase("<https://www.example.com>", "<p>&lt;https://www.example.com&gt;</p>", TestName = "Outside(autolink)")]
    public void Outside_the_subset_is_text(string markdown, string expected) =>
        Assert.That(MarkdownSubset.ToHtml(markdown), Is.EqualTo(expected));

    // Hostile input (AGENTS.md §2.5): data comes from untrusted APIs.

    [TestCase("<script>alert(1)</script>", "<p>&lt;script&gt;alert(1)&lt;/script&gt;</p>", TestName = "Hostile(script)")]
    [TestCase("<img src=x onerror=alert(1)>", "<p>&lt;img src=x onerror=alert(1)&gt;</p>", TestName = "Hostile(event attribute)")]
    [TestCase("hi <b>there</b>", "<p>hi &lt;b&gt;there&lt;/b&gt;</p>", TestName = "Hostile(inline html)")]
    [TestCase("<div>\n**x**\n</div>", "<p>&lt;div&gt;<br><strong>x</strong><br>&lt;/div&gt;</p>", TestName = "Hostile(html block)")]
    [TestCase("[x](javascript:alert(1))", "<p>x</p>", TestName = "Hostile(javascript link)")]
    [TestCase("[x](JaVaScRiPt:alert(1))", "<p>x</p>", TestName = "Hostile(mixed-case scheme)")]
    [TestCase("[x](&#106;avascript:alert(1))", "<p>x</p>", TestName = "Hostile(entity in scheme)")]
    [TestCase("[x](java%73cript:alert(1))", "<p>x</p>", TestName = "Hostile(percent in scheme)")]
    [TestCase("[x](<javascript:alert(1)>)", "<p>x</p>", TestName = "Hostile(bracketed destination)")]
    [TestCase("[x]( javascript:alert(1))", "<p>x</p>", TestName = "Hostile(leading space)")]
    [TestCase("[x](data:text/html,hi)", "<p>x</p>", TestName = "Hostile(data link)")]
    [TestCase("[x](vbscript:msgbox)", "<p>x</p>", TestName = "Hostile(vbscript link)")]
    [TestCase("[ref]\n\n[ref]: javascript:alert(1)", "<p>ref</p>", TestName = "Hostile(javascript reference link)")]
    [TestCase("[x](/a\"onmouseover=\"alert(1))", "<p><a href=\"/a&quot;onmouseover=&quot;alert(1)\">x</a></p>", TestName = "Hostile(quote in url)")]
    [TestCase("[<script>](/a)", "<p><a href=\"/a\">&lt;script&gt;</a></p>", TestName = "Hostile(script in link text)")]
    [TestCase("**<script>**", "<p><strong>&lt;script&gt;</strong></p>", TestName = "Hostile(script in strong)")]
    [TestCase("- <script>", "<ul><li>&lt;script&gt;</li></ul>", TestName = "Hostile(script in list item)")]
    [TestCase("&lt;script&gt;", "<p>&lt;script&gt;</p>", TestName = "Hostile(encoded script stays text)")]
    [TestCase("&#60;script&#62;", "<p>&lt;script&gt;</p>", TestName = "Hostile(numeric entities stay text)")]
    [TestCase("<!-- x --><script>", "<p>&lt;!-- x --&gt;&lt;script&gt;</p>", TestName = "Hostile(comment)")]
    public void Hostile_input_is_never_markup(string markdown, string expected)
    {
        var html = MarkdownSubset.ToHtml(markdown);

        Assert.That(html, Is.EqualTo(expected));
        Assert.That(MarkdownSubset.IsAllowedOutput(html), Is.True);
    }

    [Test]
    public void Deep_nesting_and_long_input_finish_quickly()
    {
        var inputs = new[]
        {
            new string('>', 10_000) + " x",
            string.Concat(Enumerable.Repeat("- ", 5_000)) + "x",
            string.Concat(Enumerable.Repeat("*a **b ", 20_000)),
            string.Concat(Enumerable.Repeat("[", 20_000)) + "x" + string.Concat(Enumerable.Repeat("](/a)", 20_000)),
        };

        foreach (var input in inputs)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var html = MarkdownSubset.ToHtml(input);
            Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)));
            Assert.That(MarkdownSubset.IsAllowedOutput(html), Is.True);
        }
    }

    // The final check on the writer's output.

    [TestCase("<p>a</p><br><strong>b</strong><em>c</em>", true)]
    [TestCase("<ul><li>a</li></ul><ol><li>b</li></ol><ol start=\"3\"></ol>", true)]
    [TestCase("<a href=\"/x?a=1&amp;b=2\">x</a>", true)]
    [TestCase("plain &lt;text&gt; &quot;", true)]
    [TestCase("", true)]
    [TestCase("<script>", false)]
    [TestCase("<p onclick=\"x\">", false)]
    [TestCase("<a href=\"/x\" onclick=\"y\">", false)]
    [TestCase("<a>", false)]
    [TestCase("<a href=\"/x\"\">", false)]
    [TestCase("<ol start=\"x\">", false)]
    [TestCase("<ol start=\"1234567890\">", false)]
    [TestCase("<P>", false)]
    [TestCase("a > b", false)]
    [TestCase("a \" b", false)]
    [TestCase("<img src=x>", false)]
    [TestCase("<br/>", false)]
    public void Is_allowed_output(string html, bool allowed) =>
        Assert.That(MarkdownSubset.IsAllowedOutput(html), Is.EqualTo(allowed));
}
