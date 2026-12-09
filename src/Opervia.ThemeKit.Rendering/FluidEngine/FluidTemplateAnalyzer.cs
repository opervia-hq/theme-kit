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
    private readonly List<DataRead> dataReads = [];
    private readonly HashSet<(string Path, int? Line)> seenReads = [];
    private readonly List<UnknownFilter> unknownFilters = [];
    private readonly FilterCollection filters;

    /// <summary>Loop variables in scope, innermost last: the path each one stands for, or null when it isn't a variable path.</summary>
    private readonly List<(string Name, IReadOnlyList<string>? Path)> loopVariables = [];

    /// <summary>Variables set by <c>assign</c> or <c>capture</c> so far: their reads aren't data reads any more.</summary>
    private readonly HashSet<string> assigned = new(StringComparer.Ordinal);

    /// <summary>The innermost statement being visited, for the line of the expressions in it.</summary>
    private Statement? current;

    /// <summary>The template's literal text so far (in source order), with outputs marked.</summary>
    private readonly StringBuilder recent = new();
    private bool inStyleElement;

    private FluidTemplateAnalyzer(FluidCompiledTemplate template, FilterCollection filters)
    {
        this.template = template;
        this.filters = filters;
        assignments = FluidAssignments.Find(template.Parsed);
    }

    /// <param name="filters">The engine's filters: any other filter name is listed in <see cref="TemplateAnalysis.UnknownFilters"/>.</param>
    public static TemplateAnalysis Analyze(FluidCompiledTemplate template, FilterCollection filters)
    {
        var analyzer = new FluidTemplateAnalyzer(template, filters);
        analyzer.VisitTemplate(template.Parsed);
        return new TemplateAnalysis(analyzer.sections, analyzer.snippets, analyzer.variables.ToList(), analyzer.placedOutputs, analyzer.dataReads, analyzer.unknownFilters);
    }

    /// <summary>Optional statements (a missing <c>{% else %}</c>) are visited as null.</summary>
    public override Statement Visit(Statement statement)
    {
        if (statement is null)
        {
            return null!;
        }

        var outer = current;
        current = statement;
        try
        {
            return base.Visit(statement);
        }
        finally
        {
            current = outer;
        }
    }

    protected override Expression VisitFilterExpression(FilterExpression expression)
    {
        if (!filters.TryGetValue(expression.Name, out _))
        {
            var known = filters.Select(f => f.Key);
            unknownFilters.Add(new UnknownFilter(expression.Name, current is null ? null : LineOf(current), Format.NameSuggestion.Closest(expression.Name, known)));
        }

        return base.VisitFilterExpression(expression);
    }

    /// <summary>Optional expressions (a loop without <c>limit</c>) are visited as null.</summary>
    public override Expression Visit(Expression expression) => expression is null ? null! : base.Visit(expression);

    protected override Statement VisitForStatement(ForStatement statement)
    {
        Visit(statement.Source);
        Visit(statement.Range);
        Visit(statement.Limit);
        Visit(statement.Offset);
        InLoop(statement.Identifier, statement.Source, statement.Statements);
        Visit(statement.Else); // The loop variable isn't set in {% else %}.
        return statement;
    }

    protected override Statement VisitTableRowStatement(TableRowStatement statement)
    {
        Visit(statement.Source);
        Visit(statement.Limit);
        Visit(statement.Offset);
        Visit(statement.Cols);
        InLoop(statement.Identifier, statement.Source, statement.Statements);
        return statement;
    }

    protected override Statement VisitAssignStatement(AssignStatement statement)
    {
        var result = base.VisitAssignStatement(statement);
        assigned.Add(statement.Identifier);
        return result;
    }

    protected override Statement VisitCaptureStatement(CaptureStatement statement)
    {
        var result = base.VisitCaptureStatement(statement);
        assigned.Add(statement.Identifier);
        return result;
    }

    /// <summary>Visits a loop body with its variable standing for one item of what it loops over.</summary>
    private void InLoop(string identifier, Expression? source, IReadOnlyList<Statement> body)
    {
        var path = source is MemberExpression member && DataPath(member) is { } over ? [.. over, DataRead.Item] : (IReadOnlyList<string>?)null;
        loopVariables.Add((identifier, path));
        foreach (var statement in body)
        {
            Visit(statement);
        }

        loopVariables.RemoveAt(loopVariables.Count - 1);
    }

    /// <summary>
    /// The path a member expression reads, with loop variables expanded, up to its first dynamic part; null when its
    /// variable isn't a data path (a loop over a range, or a variable set by <c>assign</c>).
    /// </summary>
    private List<string>? DataPath(MemberExpression expression)
    {
        if (expression.Segments is not [IdentifierSegment root, ..])
        {
            return null;
        }

        List<string> path;
        var loop = loopVariables.FindLastIndex(v => v.Name == root.Identifier);
        if (loop >= 0)
        {
            if (loopVariables[loop].Path is not { } over)
            {
                return null;
            }

            path = [.. over];
        }
        else if (assigned.Contains(root.Identifier))
        {
            return null;
        }
        else
        {
            path = [root.Identifier];
        }

        foreach (var segment in expression.Segments.Skip(1))
        {
            if (segment is IdentifierSegment identifier)
            {
                path.Add(identifier.Identifier);
            }
            else if (segment is IndexerSegment { Expression: LiteralExpression { Value: StringValue key } })
            {
                path.Add(key.ToStringValue(LiteralContext));
            }
            else if (segment is IndexerSegment { Expression: LiteralExpression { Value: NumberValue } })
            {
                path.Add(DataRead.Item);
            }
            else
            {
                break; // Dynamic access: the rest isn't known, and is allowed.
            }
        }

        return path;
    }

    /// <summary>The variable paths passed by name, for <see cref="SectionReference.Bindings"/> and <see cref="TemplateReference.Bindings"/>.</summary>
    private Dictionary<string, IReadOnlyList<string>> Bindings(IEnumerable<(string Name, Expression? Value)> arguments)
    {
        var bindings = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (name, value) in arguments)
        {
            if (value is MemberExpression member && DataPath(member) is { } path)
            {
                bindings[name] = path;
            }
            else
            {
                bindings.Remove(name); // A later argument with the same name wins.
            }
        }

        return bindings;
    }

    protected override Statement VisitParserTagStatement<T>(ParserTagStatement<T> statement)
    {
        if (statement.TagName == FluidTags.Section && statement.Value is SectionTag tag)
        {
            var id = tag.Arguments.LastOrDefault(a => a.Name == Format.SectionPlacement.IdArgument)?.Value;
            var bindings = Bindings(tag.Arguments.Where(a => a.Name != Format.SectionPlacement.IdArgument).Select(a => (a.Name, (Expression?)a.Value)));
            sections.Add(new SectionReference(Literal(tag.Name), LineOf(statement), tag.Arguments.Select(a => a.Name).ToList(), id is null ? null : Literal(id), bindings));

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
        // render's arguments are set in the snippet's own scope, so they are visited as expressions, not as assigns here.
        var arguments = (statement.AssignStatements ?? []).Select(a => (a.Identifier, (Expression?)a.Value)).ToList();
        var alias = statement.Alias ?? statement.Path;
        IReadOnlyDictionary<string, IReadOnlyList<string>> bindings = Bindings(arguments);
        if (statement.With is MemberExpression with && DataPath(with) is { } withPath)
        {
            bindings = new Dictionary<string, IReadOnlyList<string>>(bindings) { [alias] = withPath };
        }
        else if (statement.For is MemberExpression over && DataPath(over) is { } overPath)
        {
            bindings = new Dictionary<string, IReadOnlyList<string>>(bindings) { [alias] = [.. overPath, DataRead.Item] };
        }

        snippets.Add(new TemplateReference(statement.Path, LineOf(statement), bindings));
        foreach (var (_, value) in arguments)
        {
            Visit(value!);
        }

        Visit(statement.With);
        Visit(statement.For);
        return statement;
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

        if (DataPath(expression) is { Count: > 1 } read)
        {
            var line = current is null ? null : LineOf(current);
            if (seenReads.Add((string.Join('\u0000', read), line)))
            {
                dataReads.Add(new DataRead(read, line));
            }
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
            if (UnquotedValueAttribute(tag) is { } unquoted)
            {
                return (OutputPlacement.UnquotedAttribute, unquoted);
            }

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

    /// <summary>
    /// The attribute whose unquoted value an output after <paramref name="tag"/> (an unfinished tag, from its <c>&lt;</c>)
    /// would be in: <c>&lt;p class=</c> or <c>&lt;p class=a</c>. Null when the output would be anywhere else in the tag,
    /// including inside a quoted value. Follows HTML's attribute states: name, <c>=</c>, then a quoted or unquoted value,
    /// which a space or <c>/</c> ends.
    /// </summary>
    private static string? UnquotedValueAttribute(string tag)
    {
        var i = 1;
        while (i < tag.Length && !IsSpace(tag[i]) && tag[i] != '/')
        {
            i++; // The tag name.
        }

        var state = 'b'; // b: before a name, n: in a name, a: after a name, v: before a value, q: quoted value, u: unquoted value.
        var quote = '\0';
        var nameStart = 0;
        var name = "";
        for (; i < tag.Length; i++)
        {
            var c = tag[i];
            switch (state)
            {
                case 'b' when !IsSpace(c) && c != '/':
                    (state, nameStart) = ('n', i);
                    break;
                case 'n' when c == '=':
                    (name, state) = (tag[nameStart..i], 'v');
                    break;
                case 'n' when IsSpace(c) || c == '/':
                    (name, state) = (tag[nameStart..i], c == '/' ? 'b' : 'a');
                    break;
                case 'a' when c == '=':
                    state = 'v';
                    break;
                case 'a' when !IsSpace(c):
                    (state, nameStart) = (c == '/' ? 'b' : 'n', i);
                    break;
                case 'v' when c is '"' or '\'':
                    (state, quote) = ('q', c);
                    break;
                case 'v' when !IsSpace(c):
                    state = 'u';
                    break;
                case 'q' when c == quote:
                    state = 'b';
                    break;
                case 'u' when IsSpace(c):
                    state = 'b';
                    break;
            }
        }

        return state is 'v' or 'u' ? name.ToLowerInvariant() : null;

        static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';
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
