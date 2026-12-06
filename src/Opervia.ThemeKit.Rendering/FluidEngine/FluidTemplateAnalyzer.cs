using System.Text;
using System.Text.RegularExpressions;
using Fluid;
using Fluid.Ast;
using Fluid.Parser;
using Fluid.Values;

namespace Opervia.ThemeKit.Rendering.FluidEngine;

/// <summary>
/// Template analysis with Fluid's <see cref="AstVisitor"/>. Comments and raw blocks are single statements
/// with no children, so their content is never analyzed.
/// </summary>
internal sealed partial class FluidTemplateAnalyzer : AstVisitor
{
    /// <summary>Literal values convert to text without any model; this context is never rendered with.</summary>
    private static readonly TemplateContext LiteralContext = new();

    /// <summary>Enough recent text to see the tag an output is in.</summary>
    private const int RecentTextLimit = 4096;

    /// <summary>Stands in for an output in <see cref="recent"/>, so a later output isn't taken to start the value.</summary>
    private const char OutputMark = '\u0001';

    private readonly FluidCompiledTemplate template;
    private readonly List<SectionReference> sections = [];
    private readonly List<TemplateReference> snippets = [];
    private readonly SortedSet<string> variables = new(StringComparer.Ordinal);
    private readonly List<PlacedOutput> placedOutputs = [];
    private readonly IReadOnlyDictionary<OutputStatement, IReadOnlyList<string>> assignments;

    /// <summary>The template's literal text so far (in source order), with outputs marked.</summary>
    private readonly StringBuilder recent = new();
    private bool inStyleElement;

    private FluidTemplateAnalyzer(FluidCompiledTemplate template)
    {
        this.template = template;
        assignments = FluidAssignments.Find(template.Parsed);
    }

    public static TemplateAnalysis Analyze(FluidCompiledTemplate template)
    {
        var analyzer = new FluidTemplateAnalyzer(template);
        analyzer.VisitTemplate(template.Parsed);
        return new TemplateAnalysis(analyzer.sections, analyzer.snippets, analyzer.variables.ToList(), analyzer.placedOutputs);
    }

    /// <summary>Optional statements (a missing <c>{% else %}</c>) are visited as null.</summary>
    public override Statement Visit(Statement statement) => statement is null ? null! : base.Visit(statement);

    protected override Statement VisitParserTagStatement<T>(ParserTagStatement<T> statement)
    {
        if (statement.TagName == FluidTags.Section && statement.Value is SectionTag tag)
        {
            var id = tag.Arguments.LastOrDefault(a => a.Name == Format.SectionPlacement.IdArgument)?.Value;
            sections.Add(new SectionReference(Literal(tag.Name), LineOf(statement), tag.Arguments.Select(a => a.Name).ToList(), id is null ? null : Literal(id)));

            // The base visitor doesn't know this tag's value, so visit its expressions for the variables they read.
            Visit(tag.Name);
            foreach (var argument in tag.Arguments)
            {
                Visit(argument.Value);
            }
        }

        return base.VisitParserTagStatement(statement);

        static string? Literal(Expression expression) =>
            expression is LiteralExpression { Value: StringValue text } ? text.ToStringValue(LiteralContext) : null;
    }

    protected override Statement VisitRenderStatement(RenderStatement statement)
    {
        snippets.Add(new TemplateReference(statement.Path, LineOf(statement)));
        return base.VisitRenderStatement(statement);
    }

    protected override Statement VisitTextSpanStatement(TextSpanStatement statement)
    {
        var text = statement.Text.ToString();
        foreach (Match tag in StyleTag().Matches(text))
        {
            inStyleElement = tag.Groups["close"].Length == 0;
        }

        recent.Append(text);
        if (recent.Length > RecentTextLimit)
        {
            recent.Remove(0, recent.Length - RecentTextLimit);
        }

        return base.VisitTextSpanStatement(statement);
    }

    protected override Statement VisitOutputStatement(OutputStatement statement)
    {
        if (PlacementOf(recent.ToString()) is { } placement)
        {
            var filters = new List<string>();
            var input = statement.Expression;
            while (input is FilterExpression filter)
            {
                filters.Insert(0, filter.Name);
                input = filter.Input;
            }

            var variable = input is MemberExpression member && StaticPath(member) is { Count: > 0 } path ? string.Join('.', path) : null;
            placedOutputs.Add(new PlacedOutput(placement.Placement, placement.Attribute, variable, filters, LineOf(statement), assignments.GetValueOrDefault(statement)));
        }

        recent.Append(OutputMark);
        return base.VisitOutputStatement(statement);
    }

    protected override Expression VisitMemberExpression(MemberExpression expression)
    {
        if (StaticPath(expression) is (["fields" or "record", ..] or ["site", "tokens", ..]) and var path)
        {
            variables.Add(string.Join('.', path));
        }

        return base.VisitMemberExpression(expression);
    }

    /// <summary>Where an output written after <paramref name="text"/> lands, or null when that place isn't special.</summary>
    private (OutputPlacement Placement, string? Attribute)? PlacementOf(string text)
    {
        var tagStart = text.LastIndexOf('<');
        if (tagStart > text.LastIndexOf('>'))
        {
            var tag = text[tagStart..];
            if (UrlAttributeStart().Match(tag) is { Success: true } url)
            {
                return (OutputPlacement.UrlAttributeStart, url.Groups["name"].Value.ToLowerInvariant());
            }

            if (StyleAttribute().IsMatch(tag))
            {
                return (OutputPlacement.StyleAttribute, "style");
            }

            return null;
        }

        return inStyleElement ? (OutputPlacement.StyleElement, null) : null;
    }

    /// <summary>The member path up to the first dynamic part: <c>record[key].x</c> is <c>record</c>.</summary>
    private static List<string> StaticPath(MemberExpression expression)
    {
        var path = new List<string>();
        foreach (var segment in expression.Segments)
        {
            if (segment is IdentifierSegment identifier)
            {
                path.Add(identifier.Identifier);
            }
            else if (segment is IndexerSegment { Expression: LiteralExpression { Value: StringValue key } })
            {
                path.Add(key.ToStringValue(LiteralContext));
            }
            else
            {
                break; // A dynamic index or a call: the rest of the path isn't known.
            }
        }

        return path;
    }

    /// <summary>1-based line in the file, or null when the parser recorded no location.</summary>
    private int? LineOf(Statement statement)
    {
#pragma warning disable FLUID001 // Experimental in Fluid 3.0 (docs/decisions/0001); if it goes, lines become null.
        if (statement.SourceLength == 0 || statement.SourceOffset > template.Source.Length)
        {
            return null;
        }

        return template.FirstLine + template.Source.AsSpan(0, statement.SourceOffset).Count('\n');
#pragma warning restore FLUID001
    }

    /// <summary>An <c>href</c> or <c>src</c> attribute whose value has just started: <c>href="</c>, <c>src='</c>, <c>href=</c>.</summary>
    [GeneratedRegex("""\s(?<name>href|src)\s*=\s*["']?$""", RegexOptions.IgnoreCase)]
    private static partial Regex UrlAttributeStart();

    /// <summary>Inside a quoted <c>style</c> attribute value.</summary>
    [GeneratedRegex("""\sstyle\s*=\s*(?:"[^"]*|'[^']*)$""", RegexOptions.IgnoreCase)]
    private static partial Regex StyleAttribute();

    /// <summary><c>&lt;style&gt;</c> and <c>&lt;/style&gt;</c> tags, in order.</summary>
    [GeneratedRegex("""<(?<close>/?)style(?=[\s>/])""", RegexOptions.IgnoreCase)]
    private static partial Regex StyleTag();
}
