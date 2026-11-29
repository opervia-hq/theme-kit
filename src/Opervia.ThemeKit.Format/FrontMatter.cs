namespace Opervia.ThemeKit.Format;

internal enum FrontMatterKind
{
    None,
    Unclosed,
    Closed,
}

/// <param name="Json">Text between the fences (only for <see cref="FrontMatterKind.Closed"/>).</param>
/// <param name="Body">Text after the closing fence line.</param>
/// <param name="BodyStartLine">1-based line where <paramref name="Body"/> starts.</param>
internal readonly record struct FrontMatterSplit(FrontMatterKind Kind, string Json, string Body, int BodyStartLine);

/// <summary>
/// Splits optional front matter: a first line <c>---</c>, then everything up to the next <c>---</c> line
/// (spec §5.4). Fence lines may have trailing whitespace; LF and CRLF are both accepted.
/// </summary>
internal static class FrontMatter
{
    public static FrontMatterSplit Split(string text)
    {
        var lineNumber = 0;
        var jsonStart = -1;
        var position = 0;

        while (position < text.Length)
        {
            lineNumber++;
            var newline = text.IndexOf('\n', position);
            var next = newline < 0 ? text.Length : newline + 1;
            var line = text.AsSpan(position, (newline < 0 ? text.Length : newline) - position).TrimEnd();
            var isFence = line is "---";

            if (lineNumber == 1)
            {
                if (!isFence)
                {
                    break;
                }

                jsonStart = next;
            }
            else if (isFence)
            {
                return new FrontMatterSplit(FrontMatterKind.Closed, text[jsonStart..position], text[next..], lineNumber + 1);
            }

            position = next;
        }

        return jsonStart < 0
            ? new FrontMatterSplit(FrontMatterKind.None, "", text, 1)
            : new FrontMatterSplit(FrontMatterKind.Unclosed, "", "", 0);
    }
}
