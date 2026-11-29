using Fluid;
using Fluid.Ast;
using Fluid.Parser;
using Fluid.Values;

namespace Opervia.ThemeKit.Rendering.FluidEngine;

/// <summary>
/// Template analysis with Fluid's <see cref="AstVisitor"/>. Comments and raw blocks are single statements
/// with no children, so their content is never analyzed.
/// </summary>
internal sealed class FluidTemplateAnalyzer : AstVisitor
{
    /// <summary>Literal values convert to text without any model; this context is never rendered with.</summary>
    private static readonly TemplateContext LiteralContext = new();

    private readonly FluidCompiledTemplate template;
    private readonly List<TemplateReference> sections = [];
    private readonly List<TemplateReference> snippets = [];
    private readonly SortedSet<string> variables = new(StringComparer.Ordinal);

    private FluidTemplateAnalyzer(FluidCompiledTemplate template)
    {
        this.template = template;
    }

    public static TemplateAnalysis Analyze(FluidCompiledTemplate template)
    {
        var analyzer = new FluidTemplateAnalyzer(template);
        analyzer.VisitTemplate(template.Parsed);
        return new TemplateAnalysis(analyzer.sections, analyzer.snippets, analyzer.variables.ToList());
    }

    /// <summary>Optional statements (a missing <c>{% else %}</c>) are visited as null.</summary>
    public override Statement Visit(Statement statement) => statement is null ? null! : base.Visit(statement);

    protected override Statement VisitParserTagStatement<T>(ParserTagStatement<T> statement)
    {
        if (statement.TagName == FluidTags.Section && statement.Value is LiteralExpression { Value: StringValue name })
        {
            sections.Add(new TemplateReference(name.ToStringValue(LiteralContext), LineOf(statement)));
        }

        return base.VisitParserTagStatement(statement);
    }

    protected override Statement VisitRenderStatement(RenderStatement statement)
    {
        snippets.Add(new TemplateReference(statement.Path, LineOf(statement)));
        return base.VisitRenderStatement(statement);
    }

    protected override Expression VisitMemberExpression(MemberExpression expression)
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

        if (path is ["fields" or "record", ..] or ["site", "tokens", ..])
        {
            variables.Add(string.Join('.', path));
        }

        return base.VisitMemberExpression(expression);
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
}
