using System.Text.Json;
using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Tests.Mcp;

/// <summary>
/// Checks a tool's structured result against the <c>outputSchema</c> it advertises in <c>tools/list</c>, as MCP
/// clients do before accepting a result. Covers the JSON Schema keywords the SDK generates for our result records;
/// any other keyword is reported as unsupported rather than skipped, so a check can't pass by ignoring part of a schema.
/// </summary>
internal static class OutputSchema
{
    private static readonly HashSet<string> Supported = ["type", "properties", "required", "items", "description", "additionalProperties", "$schema"];

    /// <summary>Every way <paramref name="value"/> breaks <paramref name="schema"/>; empty when it matches.</summary>
    public static IReadOnlyList<string> Violations(JsonNode schema, JsonNode? value)
    {
        var violations = new List<string>();
        Check(schema.AsObject(), value, "$", violations);
        return violations;
    }

    private static void Check(JsonObject schema, JsonNode? value, string at, List<string> violations)
    {
        foreach (var keyword in schema.Select(p => p.Key).Where(k => !Supported.Contains(k)))
        {
            violations.Add($"{at}: schema keyword \"{keyword}\" is not supported by this check");
        }

        if (schema["type"] is { } type)
        {
            var allowed = type is JsonArray list ? list.Select(t => t!.GetValue<string>()).ToList() : [type.GetValue<string>()];
            if (!allowed.Contains(TypeOf(value)) && !(TypeOf(value) == "integer" && allowed.Contains("number")))
            {
                violations.Add($"{at}: expected {string.Join(" or ", allowed)}, found {TypeOf(value)}");
                return;
            }
        }

        if (value is JsonObject obj)
        {
            foreach (var name in schema["required"]?.AsArray().Select(r => r!.GetValue<string>()) ?? [])
            {
                if (!obj.ContainsKey(name))
                {
                    violations.Add($"{at}: missing required property \"{name}\"");
                }
            }

            var properties = schema["properties"]?.AsObject();
            foreach (var (name, child) in obj)
            {
                if (properties?[name] is JsonObject childSchema)
                {
                    Check(childSchema, child, $"{at}.{name}", violations);
                }
                else if (schema["additionalProperties"] is JsonValue extra && extra.GetValue<bool>() == false)
                {
                    violations.Add($"{at}: property \"{name}\" is not allowed");
                }
            }
        }

        if (value is JsonArray array && schema["items"] is JsonObject itemSchema)
        {
            for (var i = 0; i < array.Count; i++)
            {
                Check(itemSchema, array[i], $"{at}[{i}]", violations);
            }
        }
    }

    private static string TypeOf(JsonNode? value) => value switch
    {
        null => "null",
        JsonObject => "object",
        JsonArray => "array",
        JsonValue v => v.GetValueKind() switch
        {
            JsonValueKind.String => "string",
            JsonValueKind.True or JsonValueKind.False => "boolean",
            JsonValueKind.Number => v.TryGetValue<long>(out _) ? "integer" : "number",
            _ => "null",
        },
        _ => throw new ArgumentException($"unexpected JSON node {value.GetType().Name}"),
    };
}
