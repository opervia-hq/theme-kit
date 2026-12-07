using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// Explains, in words, why a theme or site file couldn't be read into its model: the full path from the file's root,
/// what the format expects there and what was found, e.g. <c>$.tokens['radius.card'].default must be text, found a
/// number (8).</c> System.Text.Json's own message names .NET types and, inside a font option, gives a path relative to
/// the option; this walks the JSON next to the model types instead.
/// </summary>
internal static class JsonShape
{
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private static readonly NullabilityInfoContext Nullability = new();

    private sealed record Mismatch(string Path, string Expected, string Found);

    /// <summary>
    /// The first value in <paramref name="json"/> that <paramref name="model"/> can't hold, as a sentence; null when
    /// the JSON itself can't be read (a syntax error, whose own message is already readable) or no value is wrong.
    /// </summary>
    /// <param name="reportedPath">System.Text.Json's path for the error, used to pick the value it stopped at.</param>
    public static string? Describe(string json, Type model, string? reportedPath)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json, documentOptions: DocumentOptions);
        }
        catch (JsonException)
        {
            return DescribeDuplicate(json); // A syntax error (null: its own message is readable) or a repeated name.
        }

        var mismatches = new List<Mismatch>();
        Walk(root, model, nullable: false, "$", mismatches);
        if (mismatches.Count == 0)
        {
            return null;
        }

        // The reported path is exact, or (inside a font option) the end of the full path.
        var tail = reportedPath is { Length: > 1 } p && p.StartsWith('$') ? p[1..] : null;
        var chosen = mismatches.FirstOrDefault(m => m.Path == reportedPath)
            ?? (tail is null ? null : mismatches.FirstOrDefault(m => m.Path.EndsWith(tail, StringComparison.Ordinal)))
            ?? mismatches[0];
        return $"{chosen.Path} must be {chosen.Expected}, found {chosen.Found}.";
    }

    /// <summary>
    /// The first property name given twice in one object, with the object's full path, e.g.
    /// <c>$.tokens['font.heading'].options[0] gives "name" more than once.</c>; null when there is none or the JSON
    /// can't be read for another reason.
    /// </summary>
    private static string? DescribeDuplicate(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                AllowDuplicateProperties = true,
            });
            return FindDuplicate(document.RootElement, "$");
        }
        catch (JsonException)
        {
            return null;
        }

        static string? FindDuplicate(JsonElement element, string path)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var property in element.EnumerateObject())
                    {
                        if (!seen.Add(property.Name))
                        {
                            return $"{path} gives \"{property.Name}\" more than once.";
                        }

                        if (FindDuplicate(property.Value, Property(path, property.Name)) is { } inner)
                        {
                            return inner;
                        }
                    }

                    return null;
                case JsonValueKind.Array:
                    var i = 0;
                    foreach (var item in element.EnumerateArray())
                    {
                        if (FindDuplicate(item, $"{path}[{i++}]") is { } inner)
                        {
                            return inner;
                        }
                    }

                    return null;
                default:
                    return null;
            }
        }
    }

    private static void Walk(JsonNode? node, Type type, bool nullable, string path, List<Mismatch> mismatches)
    {
        if (type == typeof(JsonNode) || type == typeof(JsonObject) && node is JsonObject)
        {
            return; // Any JSON value: checked later by the format's own rules, if at all.
        }

        var underlying = Nullable.GetUnderlyingType(type);
        if (node is null)
        {
            if (!nullable && underlying is null)
            {
                mismatches.Add(new Mismatch(path, Expected(type, node), "null"));
            }

            return;
        }

        type = underlying ?? type;
        if (type == typeof(TokenOption))
        {
            if (node is JsonObject option)
            {
                WalkObject(option, type, path, mismatches);
            }
            else if (!IsString(node))
            {
                mismatches.Add(new Mismatch(path, Expected(type, node), Found(node)));
            }

            return;
        }

        if (type == typeof(string))
        {
            Check(IsString(node));
        }
        else if (type == typeof(bool))
        {
            Check(node is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False);
        }
        else if (IsInteger(type))
        {
            Check(node is JsonValue v && v.GetValueKind() == JsonValueKind.Number && FitsInteger(v, type));
        }
        else if (type == typeof(decimal) || type == typeof(double))
        {
            Check(node is JsonValue v && v.GetValueKind() == JsonValueKind.Number);
        }
        else if (DictionaryValueType(type) is { } valueType)
        {
            if (node is JsonObject entries)
            {
                foreach (var (name, value) in entries)
                {
                    Walk(value, valueType, ElementMayBeNull(valueType), Property(path, name), mismatches);
                }
            }
            else
            {
                Check(false);
            }
        }
        else if (ListElementType(type) is { } elementType)
        {
            if (node is JsonArray items)
            {
                for (var i = 0; i < items.Count; i++)
                {
                    Walk(items[i], elementType, ElementMayBeNull(elementType), $"{path}[{i}]", mismatches);
                }
            }
            else
            {
                Check(false);
            }
        }
        else if (node is JsonObject obj)
        {
            WalkObject(obj, type, path, mismatches);
        }
        else
        {
            Check(false);
        }

        void Check(bool ok)
        {
            if (!ok)
            {
                mismatches.Add(new Mismatch(path, Expected(type, node), Found(node)));
            }
        }
    }

    /// <summary>A record: each property the JSON gives is checked against the model property of that camelCase name.</summary>
    private static void WalkObject(JsonObject obj, Type type, string path, List<Mismatch> mismatches)
    {
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite)
            .ToDictionary(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name), StringComparer.Ordinal);
        foreach (var (name, value) in obj)
        {
            if (properties.TryGetValue(name, out var property)) // Unknown names are ignored, as when reading.
            {
                var nullable = Nullability.Create(property).WriteState != NullabilityState.NotNull;
                Walk(value, property.PropertyType, nullable, Property(path, name), mismatches);
            }
        }
    }

    /// <summary>What the format expects, in words: "text", "a number", "a list of font files", …</summary>
    private static string Expected(Type type, JsonNode? found)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string))
        {
            return "text";
        }

        if (type == typeof(bool))
        {
            return "true or false";
        }

        if (IsInteger(type))
        {
            // A number that isn't whole, or is too large, needs the more precise word.
            return found is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? "a whole number" : "a number";
        }

        if (type == typeof(decimal) || type == typeof(double))
        {
            return "a number";
        }

        if (type == typeof(TokenOption))
        {
            return "text or an object with a \"name\"";
        }

        if (ListElementType(type) is { } element)
        {
            return $"a list of {Plural(element)}";
        }

        return "an object";
    }

    private static string Plural(Type element)
    {
        element = Nullable.GetUnderlyingType(element) ?? element;
        return element == typeof(string) ? "text values"
            : element == typeof(FontFile) ? "font files"
            : element == typeof(TokenOption) ? "options"
            : IsInteger(element) || element == typeof(decimal) || element == typeof(double) ? "numbers"
            : "objects";
    }

    /// <summary>What was found, in words, with the value when it is short: "a number (8)", "text (\"yes\")", "a list".</summary>
    private static string Found(JsonNode? node) => node switch
    {
        null => "null",
        JsonArray => "a list",
        JsonObject => "an object",
        JsonValue value => value.GetValueKind() switch
        {
            JsonValueKind.String => $"text ({Shorten(value.ToJsonString())})",
            JsonValueKind.Number => $"a number ({Shorten(value.ToJsonString())})",
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => "a value",
        },
        _ => "a value",
    };

    private static string Shorten(string json) => json.Length <= 40 ? json : json[..37] + "…";

    private static bool IsString(JsonNode node) => node is JsonValue v && v.GetValueKind() == JsonValueKind.String;

    private static bool IsInteger(Type type) => type == typeof(int) || type == typeof(long);

    private static bool FitsInteger(JsonValue value, Type type) =>
        type == typeof(int) ? value.TryGetValue<int>(out _) : value.TryGetValue<long>(out _);

    /// <summary>Elements and dictionary values may be null unless they are values (System.Text.Json's rule) or token options.</summary>
    private static bool ElementMayBeNull(Type type) =>
        type != typeof(TokenOption) && (!type.IsValueType || Nullable.GetUnderlyingType(type) is not null);

    private static Type? DictionaryValueType(Type type) =>
        GenericArgument(type, typeof(IReadOnlyDictionary<,>), 1) ?? GenericArgument(type, typeof(IDictionary<,>), 1);

    private static Type? ListElementType(Type type) =>
        type.IsArray ? type.GetElementType()
        : type == typeof(string) || DictionaryValueType(type) is not null ? null
        : GenericArgument(type, typeof(IEnumerable<>), 0);

    private static Type? GenericArgument(Type type, Type generic, int index)
    {
        var match = type.IsGenericType && type.GetGenericTypeDefinition() == generic
            ? type
            : type.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == generic);
        return match?.GetGenericArguments()[index];
    }

    /// <summary>
    /// A property step in a JSON path, written like System.Text.Json writes it: <c>.name</c>, or <c>['name']</c> when
    /// the name has a character that would make the dotted form ambiguous, e.g. <c>['radius.card']</c>.
    /// </summary>
    private static string Property(string path, string name) =>
        name.Length > 0 && name.All(c => !char.IsWhiteSpace(c) && c is not ('.' or '\'' or '"' or '[' or ']' or '(' or ')' or '/' or '\\'))
            ? $"{path}.{name}"
            : $"{path}['{name.Replace("'", "\\'", StringComparison.Ordinal)}']";
}
