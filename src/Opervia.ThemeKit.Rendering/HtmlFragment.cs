using System.Text.Json.Nodes;
using Opervia.ThemeKit.Rendering.Markdown;

namespace Opervia.ThemeKit.Rendering;

/// <summary>
/// HTML made by <see cref="MarkdownSubset"/>, the only way to create one. In a render model or a section's fields, a
/// <see cref="JsonValue"/> holding one is written as is instead of being encoded; any filter applied to it gives ordinary,
/// encoded text again (spec "Rich text"). Data read from JSON can never hold one.
/// </summary>
internal sealed class HtmlFragment
{
    private HtmlFragment(string html) => Html = html;

    public string Html { get; }

    /// <summary>The subset's HTML for <paramref name="markdown"/>.</summary>
    public static HtmlFragment FromMarkdown(string markdown) => new(MarkdownSubset.ToHtml(markdown));

    /// <summary>A JSON node holding <see cref="FromMarkdown"/>'s result, for a model or a section's fields.</summary>
    public static JsonValue NodeFromMarkdown(string markdown) => JsonValue.Create(FromMarkdown(markdown))!;

    public override string ToString() => Html;
}
