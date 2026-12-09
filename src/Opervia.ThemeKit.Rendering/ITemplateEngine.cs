using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering;

/// <summary>
/// The template engine behind the renderer (AGENTS.md §2.8). Everything outside the engine uses only this
/// interface and the plain types below, so the engine can be replaced; the conformance suite is its contract.
/// An engine applies the sandbox in AGENTS.md §6 itself: encoded output, neutral <c>raw</c>, the limits it was
/// created with, and partials served only from <see cref="TemplateRenderRequest.Partials"/>.
/// </summary>
internal interface ITemplateEngine
{
    /// <summary>
    /// Parses one template. Problems: <c>template.parse_error</c> (path with the line in the file) and
    /// <c>template.too_large</c>. <see cref="TemplateCompileResult.Template"/> is null when there are problems.
    /// </summary>
    TemplateCompileResult Compile(TemplateSource source);

    /// <summary>What a compiled template uses: sections, rendered snippets and the variable paths it reads.</summary>
    TemplateAnalysis Analyze(ICompiledTemplate template);

    /// <summary>
    /// Renders a compiled template. Failures are returned as one problem at the template's path:
    /// <c>render.max_steps_exceeded</c>, <c>render.max_recursion_exceeded</c>, <c>render.max_output_exceeded</c>,
    /// <c>render.max_collection_exceeded</c>, <c>render.timeout</c> or <c>render.error</c>. Cancelling <paramref name="cancellationToken"/> throws
    /// <see cref="OperationCanceledException"/> instead.
    /// </summary>
    Task<RenderResult> RenderAsync(TemplateRenderRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Template text to compile.</summary>
/// <param name="Path">Path relative to the theme root, used in problems, e.g. <c>layouts/home.liquid</c>.</param>
/// <param name="FirstLine">1-based line in the file where <paramref name="Text"/> starts (after front matter).</param>
internal sealed record TemplateSource(string Path, string Text, int FirstLine = 1);

/// <summary>A template compiled by an <see cref="ITemplateEngine"/>; only that engine can analyze or render it.</summary>
internal interface ICompiledTemplate
{
    /// <summary>The <see cref="TemplateSource.Path"/> it was compiled from.</summary>
    string Path { get; }
}

internal sealed record TemplateCompileResult(ICompiledTemplate? Template, IReadOnlyList<Problem> Problems);

/// <summary>
/// What a template uses, ignoring content inside <c>{% comment %}</c> and <c>{% raw %}</c>.
/// </summary>
/// <param name="Sections">Each <c>{% section %}</c> tag, in source order.</param>
/// <param name="Snippets">Each <c>{% render "name" %}</c>, in source order.</param>
/// <param name="Variables">
/// Distinct paths read under <c>fields</c>, <c>record</c> and <c>site.tokens</c>, sorted, e.g. <c>fields.headline</c>,
/// <c>record.price</c>, <c>site.tokens.color.primary</c>. A dynamic index ends the path: <c>record[key]</c> is <c>record</c>.
/// </param>
/// <param name="PlacedOutputs">
/// Each <c>{{ … }}</c> output written where HTML gives it special meaning (see <see cref="OutputPlacement"/>), in source order.
/// </param>
/// <param name="DataReads">
/// Each member read with at least one segment after its variable, in source order, with loop variables expanded
/// (see <see cref="DataRead"/>). A dynamic index ends the path; a read whose variable is set by <c>{% assign %}</c> or
/// <c>{% capture %}</c> before it, or that loops over something other than a variable path, isn't listed.
/// </param>
/// <param name="UnknownFilters">Each use of a filter name the engine doesn't have, in source order.</param>
internal sealed record TemplateAnalysis(
    IReadOnlyList<SectionReference> Sections,
    IReadOnlyList<TemplateReference> Snippets,
    IReadOnlyList<string> Variables,
    IReadOnlyList<PlacedOutput> PlacedOutputs,
    IReadOnlyList<DataRead> DataReads,
    IReadOnlyList<UnknownFilter> UnknownFilters);

/// <summary>A filter name the engine doesn't know, e.g. <c>saf_url</c>; such a filter does nothing.</summary>
/// <param name="Line">1-based line in the file, or null when the engine can't tell.</param>
/// <param name="Suggestion">The engine's filter with a close name, e.g. <c>safe_url</c>, or null.</param>
internal sealed record UnknownFilter(string Name, int? Line, string? Suggestion);

/// <summary>
/// A variable path a template reads, e.g. <c>["record", "price"]</c> for <c>record.price</c>. Inside
/// <c>{% for v in records %}</c>, <c>v.price</c> is <c>["records", "[]", "price"]</c>: <see cref="Item"/> stands for one
/// item of a list, as does a number index (<c>records[0]</c>). A quoted index is a name: <c>record["price"]</c>.
/// </summary>
/// <param name="Line">1-based line in the file, or null when the engine can't tell.</param>
internal sealed record DataRead(IReadOnlyList<string> Path, int? Line)
{
    /// <summary>One item of a list: a loop variable, or a number index.</summary>
    public const string Item = "[]";
}

/// <summary>Where in the HTML an output is written, judged from the template's literal text around it.</summary>
internal enum OutputPlacement
{
    /// <summary>At the very start of an <c>href</c> or <c>src</c> value: <c>href="{{ x }}"</c>, so it sets the URL's scheme.</summary>
    UrlAttributeStart,

    /// <summary>Anywhere inside a <c>style</c> attribute's value: <c>style="color: {{ x }}"</c>.</summary>
    StyleAttribute,

    /// <summary>Inside a <c>&lt;style&gt;</c> element.</summary>
    StyleElement,

    /// <summary>
    /// In an attribute value that isn't quoted: <c>class={{ x }}</c> or <c>class=a{{ x }}</c>. A space in the data would
    /// start a new attribute, and no encoding prevents that.
    /// </summary>
    UnquotedAttribute,
}

/// <summary>An output in a special place.</summary>
/// <param name="Attribute">The attribute name, lowercase (<c>href</c>, <c>src</c>, <c>style</c>), or null in a <c>&lt;style&gt;</c> element.</param>
/// <param name="Variable">The path the output reads, e.g. <c>fields.cta_link</c>, or null when it isn't a plain variable.</param>
/// <param name="Filters">The filters applied, first to last, e.g. <c>["downcase", "safe_url"]</c>.</param>
/// <param name="Line">1-based line in the file, or null when the engine can't tell.</param>
/// <param name="AssignFilters">
/// For a plain variable with no filters of its own (<c>{{ link }}</c>) that only <c>{% assign %}</c> sets in this
/// template, and that is assigned before this output on every path to it: the last filter of each assign to it,
/// distinct, <c>""</c> for an assign without filters. Null otherwise, including when the variable is also set by
/// <c>capture</c>, a loop or a counter.
/// </param>
internal sealed record PlacedOutput(OutputPlacement Placement, string? Attribute, string? Variable, IReadOnlyList<string> Filters, int? Line, IReadOnlyList<string>? AssignFilters = null);

/// <summary>A named reference in a template: a <c>{% render "name" %}</c>.</summary>
/// <param name="Line">1-based line in the file, or null when the engine can't tell.</param>
/// <param name="Bindings">
/// The variables it passes whose values are variable paths (as in <see cref="DataRead"/>), by the name the snippet sees:
/// <c>record: v</c>, <c>with v as car</c>, or <c>for records as car</c> (one item). Null when the engine can't tell.
/// </param>
internal sealed record TemplateReference(string Name, int? Line, IReadOnlyDictionary<string, IReadOnlyList<string>>? Bindings = null);

/// <summary>A <c>{% section "name", id: "home-latest", vehicle: v %}</c> tag.</summary>
/// <param name="Name">The component name when it is written as a quoted string, or null when it is computed.</param>
/// <param name="Line">1-based line in the file, or null when the engine can't tell.</param>
/// <param name="Arguments">The argument names, in source order, <c>id</c> included, e.g. <c>["id", "vehicle"]</c>.</param>
/// <param name="Id">The <c>id</c> argument when it is a quoted string; null when there is none or it is computed.</param>
/// <param name="Bindings">
/// The arguments whose values are variable paths (as in <see cref="DataRead"/>), by name, e.g. <c>vehicle</c> →
/// <c>["records", "[]"]</c>. Null when the engine can't tell.
/// </param>
internal sealed record SectionReference(string? Name, int? Line, IReadOnlyList<string> Arguments, string? Id = null, IReadOnlyDictionary<string, IReadOnlyList<string>>? Bindings = null);

/// <summary>Everything one render needs. The engine reads nothing else.</summary>
/// <param name="Model">The template's variables; untrusted data, only JSON (AGENTS.md §6.5).</param>
/// <param name="Partials">Templates <c>{% render "name" %}</c> may use, keyed by name, e.g. <c>card</c>.</param>
/// <param name="Sections">
/// Looks up <c>{% section "name" %}</c> by component name and placement id (null without one); null means there is
/// no such section.
/// </param>
/// <param name="Styles">The markup <c>{% theme_styles %}</c> writes, already validated; written as is.</param>
/// <param name="SiteUrl">
/// The origin <c>absolute_url</c> puts before a path, e.g. <c>https://www.example.com</c>, already validated;
/// null when there is none, and paths stay as they are.
/// </param>
internal sealed record TemplateRenderRequest(
    ICompiledTemplate Template,
    JsonObject Model,
    IReadOnlyDictionary<string, ICompiledTemplate> Partials,
    Func<string, string?, SectionContent?> Sections,
    string Styles,
    string? SiteUrl = null);

/// <summary>
/// A section's template and resolved values, rendered in a scope that adds <c>variant</c>, <c>fields</c> and the
/// tag's data arguments (evaluated where the tag is), but not <c>id</c>. A <see cref="JsonValue"/> holding an
/// <see cref="HtmlFragment"/> in <paramref name="Fields"/> is written without encoding; every other value is encoded.
/// Engines read <paramref name="Fields"/> without copying or changing it, so the caller gives a fresh object per call.
/// </summary>
internal sealed record SectionContent(ICompiledTemplate Template, string Variant, JsonObject Fields);

/// <summary>Rendered HTML, or the problems that stopped the render.</summary>
public sealed record RenderResult(string? Html, IReadOnlyList<Problem> Problems)
{
    public bool Succeeded => Html is not null;

    public static RenderResult Success(string html) => new(html, []);

    public static RenderResult Failure(Problem problem) => new(null, [problem]);
}
