using System.Collections.Immutable;
using Fluid.Ast;
using Fluid.Parser;

namespace Opervia.ThemeKit.Rendering.FluidEngine;

/// <summary>
/// Which outputs of a plain variable are set by <c>{% assign %}</c> on every path to them, and with which last filters
/// (<see cref="PlacedOutput.AssignFilters"/>). Branches and loop bodies get their own copy of what is assigned, so an
/// assign inside <c>{% if %}</c> doesn't count after it or in <c>{% else %}</c>. Statements this walk doesn't know
/// are still searched, but only as child blocks, so a gap here can only leave an output without the rule.
/// </summary>
internal sealed class FluidAssignments
{
    private readonly Dictionary<string, SortedSet<string>> lastFilters = new(StringComparer.Ordinal);
    private readonly HashSet<string> setOtherwise = new(StringComparer.Ordinal);
    private readonly Dictionary<OutputStatement, string> assignedBefore = new(ReferenceEqualityComparer.Instance);
    private bool includes;

    private FluidAssignments()
    {
    }

    /// <summary>For each output the rule applies to: the last filters of every assign to its variable.</summary>
    public static IReadOnlyDictionary<OutputStatement, IReadOnlyList<string>> Find(Fluid.IFluidTemplate template)
    {
        if (template is not FluidTemplate { Statements: { } statements })
        {
            return new Dictionary<OutputStatement, IReadOnlyList<string>>();
        }

        var walk = new FluidAssignments();
        walk.Walk(statements, []);
        if (walk.includes)
        {
            return new Dictionary<OutputStatement, IReadOnlyList<string>>();
        }

        return walk.assignedBefore
            .Where(pair => !walk.setOtherwise.Contains(pair.Value))
            .ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)walk.lastFilters[pair.Value].ToList(), ReferenceEqualityComparer.Instance as IEqualityComparer<OutputStatement>);
    }

    /// <summary>Walks one list of statements that run in order; returns what is assigned after it.</summary>
    private ImmutableHashSet<string> Walk(IReadOnlyList<Statement> statements, ImmutableHashSet<string> assigned)
    {
        foreach (var statement in statements)
        {
            switch (statement)
            {
                case AssignStatement assign:
                    LastFiltersOf(assign.Identifier).Add(assign.Value is FilterExpression filter ? filter.Name : "");
                    assigned = assigned.Add(assign.Identifier);
                    break;

                case OutputStatement { Expression: MemberExpression { Segments: [IdentifierSegment variable] } } output when assigned.Contains(variable.Identifier):
                    assignedBefore[output] = variable.Identifier;
                    break;

                case IfStatement branches:
                    Branches(branches.Statements, branches.ElseIfs, branches.Else, assigned);
                    break;

                case UnlessStatement branches:
                    Branches(branches.Statements, branches.ElseIfs, branches.Else, assigned);
                    break;

                case ForStatement loop:
                    setOtherwise.Add(loop.Identifier);
                    Branches(loop.Statements, [], loop.Else, assigned);
                    break;

                case CaseStatement cases:
                    foreach (var block in cases.Blocks)
                    {
                        Walk(block.Statements, assigned);
                    }

                    break;

                case CaptureStatement capture:
                    setOtherwise.Add(capture.Identifier);
                    Walk(capture.Statements, assigned);
                    break;

                case TableRowStatement table:
                    setOtherwise.Add(table.Identifier);
                    Walk(table.Statements, assigned);
                    break;

                case IncrementStatement counter:
                    setOtherwise.Add(counter.Identifier);
                    break;

                case DecrementStatement counter:
                    setOtherwise.Add(counter.Identifier);
                    break;

                case IncludeStatement:
                    includes = true;
                    break;

                case TagStatement block:
                    // Any other block, e.g. {% liquid %} or {% ifchanged %}: searched as a child, so its assigns
                    // never count after it. That can only leave an output without the rule, never wrongly with it.
                    Walk(block.Statements, assigned);
                    break;
            }
        }

        return assigned;
    }

    private void Branches(IReadOnlyList<Statement> then, IReadOnlyList<ElseIfStatement>? elseIfs, ElseStatement? otherwise, ImmutableHashSet<string> assigned)
    {
        Walk(then, assigned);
        foreach (var elseIf in elseIfs ?? [])
        {
            Walk(elseIf.Statements, assigned);
        }

        if (otherwise is not null)
        {
            Walk(otherwise.Statements, assigned);
        }
    }

    private SortedSet<string> LastFiltersOf(string name)
    {
        if (!lastFilters.TryGetValue(name, out var filters))
        {
            lastFilters[name] = filters = new SortedSet<string>(StringComparer.Ordinal);
        }

        return filters;
    }
}
