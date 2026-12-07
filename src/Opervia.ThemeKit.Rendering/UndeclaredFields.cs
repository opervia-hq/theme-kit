using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering;

/// <summary>
/// <c>template.undeclared_field</c> (decision 0006): a template reads a field of a data record that the list's schema
/// doesn't declare. A layout's <c>record</c> or <c>records</c> stand for its list's records; a section sees its caller's
/// variables and its arguments, a rendered snippet only its arguments, so what a variable stands for flows from layouts
/// into components and snippets. Only static paths are checked: dynamic access (<c>record[name]</c>) is allowed.
/// </summary>
internal static class UndeclaredFields
{
    /// <summary>The names an image value has (spec, field types).</summary>
    private static readonly HashSet<string> ImageNames = new(StringComparer.Ordinal) { "url", "alt", "width", "height" };

    /// <summary>A value a variable may stand for: a field of a list's schema (the whole record is an <c>object</c>).</summary>
    private sealed record Bound(DataField Field, string List, string SchemaPath, string Within);

    public static IEnumerable<Problem> Find(
        Theme theme,
        IReadOnlyDictionary<string, ICompiledTemplate> layouts,
        IReadOnlyDictionary<string, ICompiledTemplate> components,
        IReadOnlyDictionary<string, ICompiledTemplate> partials,
        IReadOnlyDictionary<ICompiledTemplate, TemplateAnalysis> analyses)
    {
        var scopes = new Dictionary<ICompiledTemplate, Dictionary<string, HashSet<Bound>>>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<ICompiledTemplate>();

        foreach (var (name, template) in layouts)
        {
            if (Roots(theme, theme.Layouts[name]) is { Count: > 0 } roots)
            {
                Merge(template, roots);
            }
        }

        while (queue.TryDequeue(out var template))
        {
            var scope = scopes[template];
            var analysis = analyses[template];
            foreach (var section in analysis.Sections)
            {
                if (section.Name is { } name && components.TryGetValue(name, out var component))
                {
                    // A section's child scope: the caller's variables, with its arguments on top.
                    var inner = scope.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                    foreach (var argument in section.Arguments)
                    {
                        inner.Remove(argument);
                    }

                    AddBindings(inner, scope, section.Bindings);
                    Merge(component, inner);
                }
            }

            foreach (var snippet in analysis.Snippets)
            {
                if (partials.TryGetValue(snippet.Name, out var partial))
                {
                    var inner = new Dictionary<string, HashSet<Bound>>(StringComparer.Ordinal);
                    AddBindings(inner, scope, snippet.Bindings);
                    Merge(partial, inner);
                }
            }
        }

        var seen = new HashSet<(string, string)>();
        foreach (var (template, scope) in scopes)
        {
            foreach (var read in analyses[template].DataReads)
            {
                if (!scope.TryGetValue(read.Path[0], out var values))
                {
                    continue;
                }

                foreach (var value in values)
                {
                    if (Check(value, read.Path) is { } message)
                    {
                        var at = read.Line is { } line ? $"{template.Path}:{line}" : template.Path;
                        if (seen.Add((at, message)))
                        {
                            yield return new Problem(at, ProblemCodes.TemplateUndeclaredField, message, ProblemSeverity.Warning);
                        }
                    }
                }
            }
        }

        void Merge(ICompiledTemplate template, Dictionary<string, HashSet<Bound>> from)
        {
            if (!scopes.TryGetValue(template, out var scope))
            {
                scopes[template] = scope = new Dictionary<string, HashSet<Bound>>(StringComparer.Ordinal);
            }

            var grew = false;
            foreach (var (name, values) in from)
            {
                if (!scope.TryGetValue(name, out var existing))
                {
                    scope[name] = existing = [];
                }

                foreach (var value in values)
                {
                    grew |= existing.Add(value);
                }
            }

            if (grew && !queue.Contains(template))
            {
                queue.Enqueue(template);
            }
        }
    }

    /// <summary>What a layout's <c>record</c> or <c>records</c> stands for, when its list has a schema.</summary>
    private static Dictionary<string, HashSet<Bound>> Roots(Theme theme, Layout layout)
    {
        var roots = new Dictionary<string, HashSet<Bound>>(StringComparer.Ordinal);
        if (layout.FrontMatter.Data is not { Source: { } list, Mode: { } mode }
            || !theme.DataSchemas.TryGetValue(list, out var file) || file.Schema is not { } schema)
        {
            return roots;
        }

        var record = new DataField { Type = "object", Fields = schema.Fields };
        if (mode == "list")
        {
            roots["records"] = [new Bound(new DataField { Type = "list", Item = record }, list, file.Path, "")];
        }
        else if (mode == "record")
        {
            roots["record"] = [new Bound(record, list, file.Path, "")];
        }

        return roots;
    }

    /// <summary>Adds each passed variable whose path leads to a schema field, as the callee sees it.</summary>
    private static void AddBindings(Dictionary<string, HashSet<Bound>> into, Dictionary<string, HashSet<Bound>> caller, IReadOnlyDictionary<string, IReadOnlyList<string>>? bindings)
    {
        foreach (var (name, path) in bindings ?? new Dictionary<string, IReadOnlyList<string>>())
        {
            if (!caller.TryGetValue(path[0], out var values))
            {
                continue;
            }

            var reached = values.Select(value => Follow(value, path)).OfType<Bound>().ToHashSet();
            if (reached.Count > 0)
            {
                into[name] = reached;
            }
        }
    }

    /// <summary>The field a path leads to from a value, or null when it leaves the schema (or isn't a field).</summary>
    private static Bound? Follow(Bound value, IReadOnlyList<string> path)
    {
        var at = value;
        foreach (var segment in path.Skip(1))
        {
            DataField? next = at.Field.Type switch
            {
                "object" => at.Field.Fields?.GetValueOrDefault(segment),
                "list" when segment is DataRead.Item or "first" or "last" => at.Field.Item,
                _ => null,
            };
            if (next is null)
            {
                return null;
            }

            at = at with { Field = next, Within = Describe(at.Within, segment) };
        }

        return at;
    }

    /// <summary>A message when the path reads a name the schema doesn't declare; null when it's declared or isn't checked.</summary>
    private static string? Check(Bound value, IReadOnlyList<string> path)
    {
        var at = value;
        foreach (var segment in path.Skip(1))
        {
            var field = at.Field;
            switch (field.Type)
            {
                case "object":
                    if (field.Fields?.GetValueOrDefault(segment) is not { } child)
                    {
                        var of = at.Within.Length == 0 ? $"the \"{at.List}\" list" : $"\"{at.Within}\" in the \"{at.List}\" list";
                        return $"\"{segment}\" isn't a field of {of}: {at.SchemaPath} doesn't declare it. Declare it there, or fix the name.";
                    }

                    at = at with { Field = child, Within = Describe(at.Within, segment) };
                    break;

                case "list":
                    if (segment is "size")
                    {
                        return null;
                    }

                    if (segment is not (DataRead.Item or "first" or "last"))
                    {
                        var list = at.Within.Length == 0 ? $"the \"{at.List}\" list" : $"\"{at.Within}\" in the \"{at.List}\" list";
                        return $"\"{segment}\" read from {list}, which is a list: read an item (a loop, [0], first or last), or size.";
                    }

                    if (field.Item is not { } item)
                    {
                        return null;
                    }

                    at = at with { Field = item, Within = Describe(at.Within, DataRead.Item) };
                    break;

                case "image":
                    return ImageNames.Contains(segment)
                        ? null
                        : $"\"{segment}\" isn't part of an image (\"{at.Within}\" in the \"{at.List}\" list): an image has url, alt, width and height.";

                default:
                    return null; // Text, numbers and the like: Liquid's own names (size, first) aren't schema fields.
            }
        }

        return null;
    }

    /// <summary>Where in a record a field is, e.g. <c>address</c> or <c>photos[]</c>; empty for the record itself.</summary>
    /// An item of the layout's own list (<c>records</c>) is a record, so it stays empty.
    private static string Describe(string within, string segment) =>
        segment == DataRead.Item ? (within.Length == 0 ? "" : within + "[]") : within.Length == 0 ? segment : $"{within}.{segment}";
}
