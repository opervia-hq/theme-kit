using System.Text.Json;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// The one set of JSON rules for theme and site files (spec "JSON files"): camelCase names,
/// no comments or trailing commas, no duplicate properties, nulls only where the model allows them.
/// </summary>
internal static class StrictJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
    };

    /// <summary>Deserializes <paramref name="json"/>, or adds a problem with <paramref name="code"/> and returns null.</summary>
    /// <param name="firstLine">1-based line in the file where <paramref name="json"/> starts.</param>
    public static T? Parse<T>(string json, string path, int firstLine, string code, List<Problem> problems)
        where T : class
    {
        try
        {
            var value = JsonSerializer.Deserialize<T>(json, Options);
            if (value is null)
            {
                problems.Add(new Problem(path, code, "Expected a JSON object but found null."));
            }

            return value;
        }
        catch (JsonException ex)
        {
            problems.Add(ToProblem(ex, path, firstLine, code));
            return null;
        }
    }

    /// <summary>A JSON error as a problem at <c>path:line</c>.</summary>
    public static Problem ToProblem(JsonException ex, string path, int firstLine, string code)
    {
        var located = ex.LineNumber is { } line ? $"{path}:{line + firstLine}" : path;
        return new Problem(located, code, Describe(ex));
    }

    /// <summary>Strips System.Text.Json's 0-based position suffix; the path already carries the 1-based line.</summary>
    private static string Describe(JsonException ex)
    {
        var message = ex.Message;
        foreach (var marker in (ReadOnlySpan<string>)[" Path: ", " LineNumber: "])
        {
            var index = message.IndexOf(marker, StringComparison.Ordinal);
            if (index >= 0)
            {
                message = message[..index];
            }
        }

        message = message.Trim();
        return ex.Path is { Length: > 1 } jsonPath ? $"{message} (at {jsonPath})" : message;
    }
}
