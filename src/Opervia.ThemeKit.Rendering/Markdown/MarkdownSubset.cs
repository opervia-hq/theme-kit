using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Parsers;
using Markdig.Parsers.Inlines;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering.Markdown;

/// <summary>
/// The Markdown subset for <c>richtext</c> fields and the <c>markdown</c> filter (docs/decisions/0003 §1, 0004):
/// paragraphs, line breaks, <c>**strong**</c>, <c>*em*</c>, <c>[text](url)</c> with a <see cref="UrlRules"/>-safe URL, and
/// one level of <c>-</c> and <c>1.</c> lists. Everything else is written as encoded text.
/// </summary>
/// <remarks>
/// Markdig parses (with HTML, code, headings, quotes, rules and autolinks turned off); this class writes the HTML itself,
/// so only the tags it knows can appear. <see cref="IsAllowedOutput"/> then checks the result once more, and if anything
/// else slipped through, the whole input is written as encoded text instead.
/// </remarks>
internal static partial class MarkdownSubset
{
    private static readonly MarkdownPipeline Pipeline = CreatePipeline();

    private static readonly TextEncoder Encoder = HtmlTextEncoder.Instance;

    /// <summary>The subset's HTML for <paramref name="markdown"/>; untrusted input is fine. Empty input gives <c>""</c>.</summary>
    public static string ToHtml(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        MarkdownDocument document;
        try
        {
            document = Markdig.Markdown.Parse(markdown, Pipeline);
        }
        catch (ArgumentException)
        {
            // Markdig refuses input nested deeper than its limit; such input is written as text.
            return Encoder.Encode(markdown);
        }

        var html = new StringBuilder();
        new Writer(markdown, html).WriteBlocks(document, tight: false, depth: 0);
        var result = html.ToString();
        return IsAllowedOutput(result) ? result : Encoder.Encode(markdown);
    }

    /// <summary>
    /// True when <paramref name="html"/> has only the subset's tags (<c>p</c>, <c>br</c>, <c>strong</c>, <c>em</c>,
    /// <c>ul</c>, <c>ol</c> with an optional numeric <c>start</c>, <c>li</c>, and <c>a</c> with only <c>href</c>), and no
    /// other <c>&lt;</c>, <c>&gt;</c> or <c>"</c>.
    /// </summary>
    public static bool IsAllowedOutput(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        var rest = AllowedTag().Replace(html, "");
        return rest.IndexOfAny(['<', '>', '"']) < 0;
    }

    private static MarkdownPipeline CreatePipeline()
    {
        var builder = new MarkdownPipelineBuilder().DisableHtml().UsePreciseSourceLocation();
        builder.BlockParsers.RemoveAll(parser => parser is ThematicBreakParser or HeadingBlockParser or QuoteBlockParser
            or HtmlBlockParser or FencedCodeBlockParser or IndentedCodeBlockParser);
        builder.InlineParsers.RemoveAll(parser => parser is CodeInlineParser or AutolinkInlineParser);
        builder.BlockParsers.Find<ParagraphBlockParser>()!.ParseSetextHeadings = false;
        return builder.Build();
    }

    /// <summary>Writes the parsed document. Every text goes through the HTML encoder; tags come only from here.</summary>
    private sealed class Writer(string source, StringBuilder html)
    {
        /// <param name="tight">Inside an item of a tight list, where paragraphs have no <c>&lt;p&gt;</c>.</param>
        /// <param name="depth">0 at the top, 1 inside a list item: a list there is a nested list, written as text.</param>
        public void WriteBlocks(ContainerBlock container, bool tight, int depth)
        {
            var first = true;
            foreach (var block in container)
            {
                switch (block)
                {
                    case LinkReferenceDefinitionGroup:
                        continue; // [label]: url lines define links and are not shown, as in CommonMark.
                    case ParagraphBlock { Inline: { } inline } when tight:
                        if (!first)
                        {
                            html.Append("<br>");
                        }

                        WriteInlines(inline);
                        break;
                    case ParagraphBlock { Inline: { } inline }:
                        html.Append("<p>");
                        WriteInlines(inline);
                        html.Append("</p>");
                        break;
                    case ListBlock list when depth == 0:
                        WriteList(list);
                        break;
                    default:
                        // A nested list, or anything else Markdig produced: its source, as text.
                        WriteSourceText(block, tight);
                        break;
                }

                first = false;
            }
        }

        private void WriteList(ListBlock list)
        {
            var tag = list.IsOrdered ? "ol" : "ul";
            html.Append('<').Append(tag);
            // CommonMark allows at most 9 digits; written as digits without leading zeros, never parsed.
            if (list.IsOrdered && list.OrderedStart is { Length: > 0 and <= 9 } start && start.All(char.IsAsciiDigit)
                && start.TrimStart('0') is var digits && digits != "1")
            {
                html.Append(" start=\"").Append(digits.Length == 0 ? "0" : digits).Append('"');
            }

            html.Append('>');
            foreach (var item in list.OfType<ListItemBlock>())
            {
                html.Append("<li>");
                WriteBlocks(item, tight: !list.IsLoose, depth: 1);
                html.Append("</li>");
            }

            html.Append("</").Append(tag).Append('>');
        }

        private void WriteSourceText(Block block, bool tight)
        {
            var lines = Source(block).Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).Select(Encoder.Encode);
            var text = string.Join("<br>", lines);
            if (tight)
            {
                html.Append("<br>").Append(text);
            }
            else
            {
                html.Append("<p>").Append(text).Append("</p>");
            }
        }

        private void WriteInlines(ContainerInline container)
        {
            foreach (var inline in container)
            {
                WriteInline(inline);
            }
        }

        private void WriteInline(Inline inline)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    html.Append(Encoder.Encode(literal.Content.ToString()));
                    break;
                case LineBreakInline:
                    html.Append("<br>");
                    break;
                case HtmlEntityInline entity:
                    html.Append(Encoder.Encode(entity.Transcoded.ToString()));
                    break;
                case EmphasisInline { DelimiterCount: 2 } strong:
                    html.Append("<strong>");
                    WriteInlines(strong);
                    html.Append("</strong>");
                    break;
                case EmphasisInline { DelimiterCount: 1 } em:
                    html.Append("<em>");
                    WriteInlines(em);
                    html.Append("</em>");
                    break;
                case LinkInline { IsImage: true } image:
                    html.Append(Encoder.Encode(Source(image)));
                    break;
                case LinkInline link:
                    WriteLink(link);
                    break;
                case ContainerInline container:
                    WriteInlines(container);
                    break;
                default:
                    html.Append(Encoder.Encode(Source(inline)));
                    break;
            }
        }

        /// <summary>A link whose URL is refused is written as its text only (docs/decisions/0003 §1).</summary>
        private void WriteLink(LinkInline link)
        {
            var url = link.GetDynamicUrl?.Invoke() ?? link.Url;
            if (url is null || !UrlRules.IsSafe(url))
            {
                WriteInlines(link);
                return;
            }

            html.Append("<a href=\"").Append(Encoder.Encode(url)).Append("\">");
            WriteInlines(link);
            html.Append("</a>");
        }

        private string Source(MarkdownObject node) =>
            node.Span.Start >= 0 && node.Span.End < source.Length && node.Span.Length > 0
                ? source.Substring(node.Span.Start, node.Span.Length)
                : "";
    }

    [GeneratedRegex("""<(?:/?(?:p|strong|em|ul|li)|br|ol(?: start="[0-9]{1,9}")?|/ol|a href="[^"<>]*"|/a)>""")]
    private static partial Regex AllowedTag();
}
