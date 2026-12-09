using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// <c>theme.unknown_property</c> (open question 1): properties of a theme file that the format doesn't define, which
/// <see cref="StrictJson"/> would otherwise drop without a word. The JSON is walked alongside the model it was read into,
/// with the same camelCase names. Objects that hold names of the author's choosing (tokens, fields, defaults, brand) are
/// dictionaries in the model, so only their values are checked; values the model keeps as JSON aren't checked at all.
/// </summary>
internal static class UnknownProperties
{
    /// <summary>The object form of a token option, which a converter reads (spec "Fonts").</summary>
    private static readonly string[] TokenOptionProperties = [nameof(TokenOption.Name), nameof(TokenOption.Fallback), nameof(TokenOption.Files)];

    /// <summary>One warning per unknown property, at <c>path:line</c>, with a "did you mean" when a known name is close.</summary>
    /// <param name="json">JSON that <see cref="StrictJson"/> has already read into <paramref name="model"/> without errors.</param>
    /// <param name="firstLine">1-based line in the file where <paramref name="json"/> starts.</param>
    public static IReadOnlyList<Problem> Find(string json, Type model, string path, int firstLine)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        var walk = new Walk(bytes, path, firstLine);
        var reader = new Utf8JsonReader(bytes);
        if (reader.Read())
        {
            walk.Value(ref reader, model, "");
        }

        return walk.Problems;
    }

    private sealed class Walk(byte[] bytes, string path, int firstLine)
    {
        public List<Problem> Problems { get; } = [];

        public void Value(ref Utf8JsonReader reader, Type? type, string at)
        {
            type = type is null ? null : Nullable.GetUnderlyingType(type) ?? type;
            if (reader.TokenType == JsonTokenType.StartArray)
            {
                var element = type is null ? null : ElementType(type);
                var index = 0;
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    Value(ref reader, element, $"{at}[{index++}]");
                }

                return;
            }

            if (reader.TokenType != JsonTokenType.StartObject)
            {
                return; // A string, number, boolean or null: no properties.
            }

            if (type is null || IsJson(type))
            {
                reader.Skip();
                return;
            }

            if (DictionaryValueType(type) is { } valueType)
            {
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    var key = reader.GetString()!;
                    reader.Read();
                    Value(ref reader, valueType, Join(at, key));
                }

                return;
            }

            var known = KnownProperties(type);
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var name = reader.GetString()!;
                var offset = reader.TokenStartIndex;
                reader.Read();
                if (known.TryGetValue(name, out var propertyType))
                {
                    Value(ref reader, propertyType, Join(at, name));
                    continue;
                }

                var hint = NameSuggestion.Closest(name, known.Keys) is { } close ? $" Did you mean \"{close}\"?" : "";
                Problems.Add(new Problem($"{path}:{LineAt(offset)}", ProblemCodes.ThemeUnknownProperty, $"Unknown property \"{Join(at, name)}\": it is ignored.{hint}", ProblemSeverity.Warning));
                reader.Skip();
            }
        }

        private int LineAt(long offset) => firstLine + bytes.AsSpan(0, (int)offset).Count((byte)'\n');
    }

    private static string Join(string at, string name) => at.Length == 0 ? name : $"{at}.{name}";

    /// <summary>Values the model keeps as JSON (field defaults and values): any shape is allowed.</summary>
    private static bool IsJson(Type type) => typeof(JsonNode).IsAssignableFrom(type) || type == typeof(JsonElement) || type == typeof(object);

    private static Type? DictionaryValueType(Type type) =>
        new[] { type }.Concat(type.GetInterfaces())
            .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() is var d && (d == typeof(IReadOnlyDictionary<,>) || d == typeof(IDictionary<,>)))
            .Select(t => t.GetGenericArguments())
            .Where(args => args[0] == typeof(string))
            .Select(args => args[1])
            .FirstOrDefault();

    private static Type? ElementType(Type type) =>
        type.IsArray ? type.GetElementType() : new[] { type }.Concat(type.GetInterfaces())
            .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            .Select(t => t.GetGenericArguments()[0])
            .FirstOrDefault();

    /// <summary>The JSON names the model reads, with each one's type: settable properties and constructor parameters.</summary>
    private static Dictionary<string, Type> KnownProperties(Type type)
    {
        var parameters = type.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.Name).OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            .Where(p => type == typeof(TokenOption) ? TokenOptionProperties.Contains(p.Name) : p.SetMethod is { IsPublic: true } || parameters.Contains(p.Name));

        return properties.ToDictionary(
            p => p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(p.Name),
            p => p.PropertyType,
            StringComparer.Ordinal);
    }
}
