using System.Text;
using System.Text.Encodings.Web;

namespace Opervia.ThemeKit.Rendering;

/// <summary>
/// The output encoder (AGENTS.md §6.1, open question 14): escapes the five characters that mean something in HTML text and
/// quoted attribute values (<c>&lt;</c> <c>&gt;</c> <c>&amp;</c> <c>"</c> <c>'</c>) and writes everything else as
/// characters, so pages are UTF-8 text rather than <c>&amp;#xE9;</c> references. A lone surrogate, which isn't text and
/// can't be written as UTF-8, becomes U+FFFD (the base class does this). So do C0 control characters other than tab, line
/// feed and carriage return, and the noncharacters U+FFFE and U+FFFF: a NUL in data is never written into a page. The
/// escapes are those <see cref="HtmlEncoder.Default"/> writes.
/// </summary>
internal sealed class HtmlTextEncoder : TextEncoder
{
    public static HtmlTextEncoder Instance { get; } = new();

    private HtmlTextEncoder()
    {
    }

    /// <summary><c>&amp;quot;</c> and <c>&amp;#x27;</c> are the longest escapes.</summary>
    public override int MaxOutputCharactersPerInputCharacter => 6;

    public override bool WillEncode(int unicodeScalar) => unicodeScalar is '<' or '>' or '&' or '"' or '\'' || IsReplaced(unicodeScalar);

    /// <summary>Written as U+FFFD: C0 controls except tab, line feed and carriage return, and U+FFFE and U+FFFF.</summary>
    private static bool IsReplaced(int unicodeScalar) => unicodeScalar is (< 0x20 and not ('\t' or '\n' or '\r')) or 0xFFFE or 0xFFFF;

    public override unsafe int FindFirstCharacterToEncode(char* text, int textLength)
    {
        // Surrogates are handed to the base class too, so it can pass pairs through and replace lone ones.
        var span = new ReadOnlySpan<char>(text, textLength);
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] is '<' or '>' or '&' or '"' or '\'' || char.IsSurrogate(span[i]) || IsReplaced(span[i]))
            {
                return i;
            }
        }

        return -1;
    }

    public override unsafe bool TryEncodeUnicodeScalar(int unicodeScalar, char* buffer, int bufferLength, out int numberOfCharactersWritten)
    {
        var output = new Span<char>(buffer, bufferLength);
        var text = unicodeScalar switch
        {
            '<' => "&lt;",
            '>' => "&gt;",
            '&' => "&amp;",
            '"' => "&quot;",
            '\'' => "&#x27;",
            _ when IsReplaced(unicodeScalar) => "\uFFFD",
            _ => null,
        };

        if (text is not null)
        {
            numberOfCharactersWritten = text.Length;
            return text.AsSpan().TryCopyTo(output) || Fail(out numberOfCharactersWritten);
        }

        // Anything else asked of us (U+FFFD for a lone surrogate) is written as itself.
        // The base class asks only for what WillEncode reports, plus that U+FFFD.
        return Rune.TryCreate(unicodeScalar, out var rune) && rune.TryEncodeToUtf16(output, out numberOfCharactersWritten) || Fail(out numberOfCharactersWritten);

        static bool Fail(out int written)
        {
            written = 0;
            return false;
        }
    }
}
