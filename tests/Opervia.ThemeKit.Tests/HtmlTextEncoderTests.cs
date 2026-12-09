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

    [Test]
    public void Only_the_five_are_reported_as_encoded()
    {
        var encoded = Enumerable.Range(0, 0x10000).Where(c => !char.IsSurrogate((char)c) && HtmlTextEncoder.Instance.WillEncode(c));
        Assert.That(encoded, Is.EquivalentTo(new[] { '"', '&', '\'', '<', '>' }.Select(c => (int)c)));
    }
}
