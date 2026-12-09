using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary><see cref="HtmlTextEncoder"/>: five escapes, everything else written as UTF-8 text (open question 14).</summary>
public class HtmlTextEncoderTests
{
    private static string Encode(string text) => HtmlTextEncoder.Instance.Encode(text);

    [TestCase("<", "&lt;")]
    [TestCase(">", "&gt;")]
    [TestCase("&", "&amp;")]
    [TestCase("\"", "&quot;")]
    [TestCase("'", "&#x27;")]
    public void The_five_characters_are_escaped(string text, string expected)
    {
        Assert.That(Encode(text), Is.EqualTo(expected));
    }

    [TestCase("café crème brûlée", TestName = "Other_text_is_written_as_itself(accents)")]
    [TestCase("नमस्ते दुनिया", TestName = "Other_text_is_written_as_itself(Devanagari)")]
    [TestCase("😀 👍🏽", TestName = "Other_text_is_written_as_itself(emoji, surrogate pairs)")]
    [TestCase("a+b=c `d` ~ /e?f#g", TestName = "Other_text_is_written_as_itself(ASCII punctuation)")]
    [TestCase("Größe · © — “quotes”", TestName = "Other_text_is_written_as_itself(symbols)")]
    [TestCase("", TestName = "Other_text_is_written_as_itself(empty)")]
    public void Other_text_is_written_as_itself(string text)
    {
        Assert.That(Encode(text), Is.EqualTo(text));
    }

    [Test]
    public void Hostile_text_in_any_script_is_escaped()
    {
        Assert.That(Encode("<script>alert('नमस्ते')</script>\" onload=\"x"),
            Is.EqualTo("&lt;script&gt;alert(&#x27;नमस्ते&#x27;)&lt;/script&gt;&quot; onload=&quot;x"));
    }

    [Test]
    public void A_lone_surrogate_becomes_the_replacement_character()
    {
        // Built in code: a lone surrogate in an attribute argument doesn't survive the assembly's metadata.
        Assert.Multiple(() =>
        {
            Assert.That(Encode("a" + '\uD800' + "b"), Is.EqualTo("a�b"), "high");
            Assert.That(Encode("a" + '\uDC00'), Is.EqualTo("a�"), "low, at the end");
            Assert.That(Encode(new string(['\uDC00', '\uD800'])), Is.EqualTo("��"), "reversed pair");
            Assert.That(Encode("<" + '\uD800'), Is.EqualTo("&lt;�"), "after an escape");
        });
    }

    [Test]
    public void Long_text_with_escapes_throughout_is_encoded_whole()
    {
        var text = string.Concat(Enumerable.Repeat("é<ü>&\"'नमस्ते", 5_000));
        var expected = string.Concat(Enumerable.Repeat("é&lt;ü&gt;&amp;&quot;&#x27;नमस्ते", 5_000));

        Assert.That(Encode(text), Is.EqualTo(expected));
    }

    // Built in code, like the surrogates: a NUL doesn't survive an attribute argument either.
    [TestCase(0x00, TestName = "A_control_character_becomes_the_replacement_character(NUL)")]
    [TestCase(0x01, TestName = "A_control_character_becomes_the_replacement_character(U+0001)")]
    [TestCase(0x1B, TestName = "A_control_character_becomes_the_replacement_character(ESC)")]
    [TestCase(0x1F, TestName = "A_control_character_becomes_the_replacement_character(U+001F)")]
    [TestCase(0xFFFE, TestName = "A_control_character_becomes_the_replacement_character(U+FFFE)")]
    [TestCase(0xFFFF, TestName = "A_control_character_becomes_the_replacement_character(U+FFFF)")]
    public void A_control_character_becomes_the_replacement_character(int character)
    {
        var c = (char)character;
        Assert.Multiple(() =>
        {
            Assert.That(Encode("a" + c + "b"), Is.EqualTo("a�b"), "inside");
            Assert.That(Encode(c.ToString()), Is.EqualTo("�"), "alone");
            Assert.That(Encode("<" + c + c + "é"), Is.EqualTo("&lt;��é"), "after an escape, twice");
        });
    }

    [Test]
    public void Tab_line_feed_and_carriage_return_are_kept()
    {
        Assert.That(Encode("a\tb\nc\r\nd"), Is.EqualTo("a\tb\nc\r\nd"));
    }

    [Test]
    public void The_five_and_the_replaced_characters_are_reported_as_encoded()
    {
        var replaced = Enumerable.Range(0, 0x20).Where(c => c is not ('\t' or '\n' or '\r')).Concat([0xFFFE, 0xFFFF]);

        var encoded = Enumerable.Range(0, 0x10000).Where(c => !char.IsSurrogate((char)c) && HtmlTextEncoder.Instance.WillEncode(c));

        Assert.That(encoded, Is.EquivalentTo(new[] { '"', '&', '\'', '<', '>' }.Select(c => (int)c).Concat(replaced)));
    }

    [Test]
    public async Task Control_characters_in_data_never_reach_the_page()
    {
        const string hostile = "a\u0000b\u0001c\u001Bd￾e￿\tf";
        const string written = "a�b�c�d�e�\tf";
        using var harness = new RenderHarness().WithLayout("""
            ---
            { "data": { "source": "inventory", "mode": "list" } }
            ---
            {% assign r = records.first %}{% capture c %}[{{ r.model }}]{% endcapture %}<p title="{{ r.model }}">{{ r.model }}</p>{{ r.model | markdown }}{{ c }}{{ r.model | raw }}{% render "card", record: r %}
            """);
        var data = RenderHarness.Inventory();
        data["inventory"]![0]!["model"] = hostile;

        var html = await harness.RenderHtmlAsync(data: data);

        Assert.That(html, Does.Not.Match("[\u0000-\u0008\u000B\u000C\u000E-\u001F￾￿]"));
        Assert.That(html, Is.EqualTo($"<p title=\"{written}\">{written}</p><p>{written}</p>[{written}]{written}<p>{written}|$32,990</p>"));
    }
}
