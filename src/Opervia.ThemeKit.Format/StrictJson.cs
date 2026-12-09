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
    /// <param name="warnUnknown">Also warn about properties the model doesn't read (<c>theme.unknown_property</c>).</param>
    public static T? Parse<T>(string json, string path, int firstLine, string code, List<Problem> problems, bool warnUnknown = false)
        where T : class
    {
        try
        {
            var value = JsonSerializer.Deserialize<T>(json, Options);
            if (value is null)
            {
                problems.Add(new Problem(path, code, "Expected a JSON object but found null."));
            }
            else if (warnUnknown)
            {
                problems.AddRange(UnknownProperties.Find(json, typeof(T), path, firstLine));
            }

            return value;
        }
        catch (JsonException ex)
        {
            // A value of the wrong type: say so in the format's words, with the full path (JsonShape).
            var wrongType = JsonShape.Describe(json, typeof(T), ex.Path);
            problems.Add(wrongType is null ? ToProblem(ex, path, firstLine, code) : new Problem(Locate(ex, path, firstLine), code, wrongType));
            return null;
        }
    }

    /// <summary>A JSON error as a problem at <c>path:line</c>.</summary>
    public static Problem ToProblem(JsonException ex, string path, int firstLine, string code) =>
        new(Locate(ex, path, firstLine), code, Describe(ex));

    private static string Locate(JsonException ex, string path, int firstLine) =>
        ex.LineNumber is { } line ? $"{path}:{line + firstLine}" : path;

    /// <summary>
    /// Strips System.Text.Json's 0-based position suffix (the path already carries the 1-based line), and never lets
    /// a .NET type name through: a conversion error that <see cref="JsonShape"/> couldn't explain is said in words.
    /// </summary>
    private static string Describe(JsonException ex)
    {
        if (ex.Message.Contains("could not be converted to", StringComparison.Ordinal))
        {
            return ex.Path is { Length: > 1 } at ? $"{at} has a value of the wrong type." : "A value has the wrong type.";
        }

        var message = ex.Message;
        foreach (var marker in (ReadOnlySpan<string>)[" Path: ", " LineNumber: "])
        {
            var index = message.IndexOf(marker, StringComparison.Ordinal);
            if (index >= 0)
            {
                message = message[..index];
            }
        }

        // Last guard: System.Text.Json sometimes names the .NET type being read ("… of type 'Opervia…'").
        message = System.Text.RegularExpressions.Regex.Replace(message, @"\s+(?:on|of|for) type '[^']*'", "");
        message = message.Trim();
        return ex.Path is { Length: > 1 } jsonPath ? $"{message} (at {jsonPath})" : message;
    }
}
