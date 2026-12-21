using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// Checks sample data against a theme's data schemas (decision 0006). Every problem is a warning: data is untrusted and
/// rendered as it is, so a record that breaks its schema never stops a page. Only lists that have a schema are checked.
/// <para>
/// Paths are the data file's name, <c>#</c>, then the value's full path, e.g. <c>data.json#properties[2].price</c>.
/// </para>
/// <para>
/// The CLI, the dev server and the MCP server run this on the data they read; a host runs it on the data it supplies.
/// </para>
/// </summary>
public static partial class DataChecker
{
    /// <summary>
    /// The problems in <paramref name="data"/> against <paramref name="theme"/>'s schemas, in data order: every one a
    /// warning (<see cref="ProblemCodes.DataMissingField"/>, <see cref="ProblemCodes.DataInvalidFieldType"/>,
    /// <see cref="ProblemCodes.DataUnknownField"/>). A list with no schema, or a schema whose list the data doesn't have,
    /// isn't checked.
    /// </summary>
    /// <param name="theme">The theme, from <c>ThemeCheck.Run</c>.</param>
    /// <param name="data">The data, e.g. from <see cref="DataLoader.Parse"/>.</param>
    /// <param name="fileName">The data file's name, e.g. <c>data.json</c>, used in paths.</param>
    public static IReadOnlyList<Problem> Check(Theme theme, JsonObject data, string fileName = DataLoader.DefaultFileName)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(data);
        var problems = new List<Problem>();
        foreach (var file in theme.DataSchemas.Values.OrderBy(f => f.List, StringComparer.Ordinal))
        {
            if (file.Schema is not { } schema || !data.TryGetPropertyValue(file.List, out var list))
            {
                continue; // An unreadable schema is already reported; a list the data doesn't have is nothing to check.
            }

            if (list is not JsonArray records)
            {
                Add(problems, fileName, file.List, ProblemCodes.DataInvalidFieldType, $"\"{file.List}\" must be a list of records, found {Describe(list)}.");
                continue;
            }

            for (var i = 0; i < records.Count; i++)
            {
                var at = $"{file.List}[{i}]";
                if (records[i] is JsonObject record)
                {
                    CheckFields(problems, fileName, at, schema.Fields, record);
                }
                else
                {
                    Add(problems, fileName, at, ProblemCodes.DataInvalidFieldType, $"A record must be an object, found {Describe(records[i])}.");
                }
            }
        }

        return problems;
    }

    private static void CheckFields(List<Problem> problems, string file, string at, IReadOnlyDictionary<string, DataField> fields, JsonObject value)
    {
        foreach (var (name, field) in fields)
        {
            if (!value.TryGetPropertyValue(name, out var item) || item is null)
            {
                if (field.Required)
                {
                    Add(problems, file, $"{at}.{name}", ProblemCodes.DataMissingField, $"\"{name}\" is required by the schema.");
                }

                continue;
            }

            CheckValue(problems, file, $"{at}.{name}", field, item);
        }

        foreach (var (name, _) in value)
        {
            if (!fields.ContainsKey(name))
            {
                Add(problems, file, $"{at}.{name}", ProblemCodes.DataUnknownField, $"The schema doesn't declare \"{name}\".");
            }
        }
    }

    private static void CheckValue(List<Problem> problems, string file, string at, DataField field, JsonNode value)
    {
        if (Mismatch(field, value) is { } why)
        {
            Add(problems, file, at, ProblemCodes.DataInvalidFieldType, $"Must be {why}.");
            return;
        }

        if (field.Type == "object" && field.Fields is { } fields)
        {
            CheckFields(problems, file, at, fields, (JsonObject)value);
        }
        else if (field.Type == "list" && field.Item is { } item)
        {
            var items = (JsonArray)value;
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is null)
                {
                    Add(problems, file, $"{at}[{i}]", ProblemCodes.DataInvalidFieldType, $"Must be {Expected(item)}, found null.");
                }
                else
                {
                    CheckValue(problems, file, $"{at}[{i}]", item, items[i]!);
                }
            }
        }
    }

    /// <summary>
    /// Why <paramref name="value"/> doesn't fit <paramref name="field"/>'s own type (not its fields or items), as the end
    /// of "Must be …"; null when it fits. Also used by <see cref="DataSchemaScaffold"/> to infer types by the same rules.
    /// </summary>
    internal static string? Mismatch(DataField field, JsonNode value) =>
        field.Type switch
        {
            "text" => Text(value, field.MaxLength),
            "markdown" => IsString(value, out _) ? null : $"a string of Markdown, found {Describe(value)}",
            "number" => value.GetValueKind() == JsonValueKind.Number ? null : $"a number, found {Describe(value)}",
            "boolean" => value.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? null : $"true or false, found {Describe(value)}",
            "choice" => IsString(value, out var choice) && field.Options!.Contains(choice) ? null : $"one of {string.Join(", ", field.Options!.Select(o => $"\"{o}\""))}, found {Describe(value)}",
            "link" => IsString(value, out var url) && UrlRules.IsSafe(url) ? null : $"a safe link (relative, or http, https, mailto or tel), found {Describe(value)}",
            "image" => Image(value),
            "color" => IsString(value, out var color) && TokenValues.IsWellFormed("color", color) ? null : $"a color (#rgb, #rrggbb or #rrggbbaa), found {Describe(value)}",
            "date" => IsString(value, out var date) && IsDate(date) ? null : $"an ISO 8601 date or date-time, e.g. 2026-12-07, found {Describe(value)}",
            "object" => value is JsonObject ? null : $"an object, found {Describe(value)}",
            "list" => value is JsonArray ? null : $"a list, found {Describe(value)}",
            _ => null, // An invalid schema is reported by validate; its fields aren't checked.
        };

    private static string? Text(JsonNode value, int? maxLength)
    {
        if (!IsString(value, out var text))
        {
            return $"text, found {Describe(value)}";
        }

        var length = text.EnumerateRunes().Count();
        return length > maxLength ? $"at most {maxLength} characters, found {length}" : null;
    }

    /// <summary>An image is <c>{ url, alt, width, height }</c>: a safe <c>url</c> is needed; the rest, when present, must have their types.</summary>
    private static string? Image(JsonNode value)
    {
        if (value is not JsonObject image)
        {
            return $"an image object {{ \"url\", \"alt\", \"width\", \"height\" }}, found {Describe(value)}";
        }

        if (!image.TryGetPropertyValue("url", out var url) || url is null || !IsString(url, out var link) || !UrlRules.IsSafe(link))
        {
            return "an image with a safe \"url\"";
        }

        if (image.TryGetPropertyValue("alt", out var alt) && alt is not null && !IsString(alt, out _))
        {
            return $"an image whose \"alt\" is text, found {Describe(alt)}";
        }

        foreach (var size in new[] { "width", "height" })
        {
            if (image.TryGetPropertyValue(size, out var number) && number is not null && number.GetValueKind() != JsonValueKind.Number)
            {
                return $"an image whose \"{size}\" is a number, found {Describe(number)}";
            }
        }

        return null;
    }

    private static string Expected(DataField field) => field.Type switch
    {
        "image" => "an image",
        "object" => "an object",
        "list" => "a list",
        { } type => $"a {type} value",
        null => "a value",
    };

    /// <summary><c>YYYY-MM-DD</c>, optionally followed by <c>THH:MM</c>, seconds, a fraction and <c>Z</c> or an offset; a real calendar date.</summary>
    private static bool IsDate(string text)
    {
        var match = IsoDate().Match(text);
        return match.Success
            && DateOnly.TryParseExact(match.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            && (!match.Groups["hour"].Success || (int.Parse(match.Groups["hour"].Value, CultureInfo.InvariantCulture) < 24 && int.Parse(match.Groups["minute"].Value, CultureInfo.InvariantCulture) < 60
                && (!match.Groups["second"].Success || int.Parse(match.Groups["second"].Value, CultureInfo.InvariantCulture) < 60)));
    }

    /// <summary>
    /// A string that is valid Unicode. Text that isn't (a lone surrogate) is no string at all here, so every string type
    /// reports it as the wrong type, and <see cref="Describe"/> says why. Never throws.
    /// </summary>
    private static bool IsString(JsonNode value, out string text) => JsonText.Read(value, out text) == JsonTextKind.Valid;

    /// <summary>A value in the format's words, short: <c>text ("15990")</c>, <c>a number (15990)</c>, <c>a list</c>.</summary>
    private static string Describe(JsonNode? value)
    {
        if (value is null)
        {
            return "null";
        }

        if (JsonText.Read(value, out _) == JsonTextKind.Invalid)
        {
            // Not quoted: System.Text.Json can't write it back (ToJsonString throws), and it couldn't be shown anyway.
            return "text that isn't valid Unicode (a lone surrogate)";
        }

        return value.GetValueKind() switch
        {
            JsonValueKind.String => $"text ({Short(value.ToJsonString())})",
            JsonValueKind.Number => $"a number ({Short(value.ToJsonString())})",
            JsonValueKind.True or JsonValueKind.False => $"{value.ToJsonString()}",
            JsonValueKind.Object => "an object",
            JsonValueKind.Array => "a list",
            _ => "null",
        };

        static string Short(string json) => json.Length <= 40 ? json : json[..37] + "…";
    }

    private static void Add(List<Problem> problems, string file, string at, string code, string message) =>
        problems.Add(new Problem($"{file}#{at}", code, message, ProblemSeverity.Warning));

    [GeneratedRegex(@"^(?<date>\d{4}-\d{2}-\d{2})(?:T(?<hour>\d{2}):(?<minute>\d{2})(?::(?<second>\d{2})(?:\.\d+)?)?(?:Z|[+-]\d{2}:\d{2})?)?$")]
    private static partial Regex IsoDate();
}
