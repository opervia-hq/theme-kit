using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Opervia.ThemeKit.Format;

/// <summary>A scaffolded file and what the caller should know about it, e.g. a field typed <c>text</c> because its values were mixed.</summary>
internal sealed record DataSchemaScaffoldResult(ScaffoldFile File, IReadOnlyList<string> Notes);

/// <summary>
/// A first <c>data/&lt;list&gt;.schema.json</c> inferred from sample data (decision 0006, "MCP"). Nothing is marked
/// <c>required</c> and <c>key</c> is left out. Inference: a string is <c>text</c>, or <c>date</c> when every value is
/// ISO 8601; a number is <c>number</c> and a boolean <c>boolean</c>; an object with <c>url</c> is <c>image</c>, any other
/// object <c>object</c>; an array is <c>list</c> with an inferred <c>item</c>; mixed values are <c>text</c>; and nesting
/// stops at the two-level limit, anything deeper being <c>text</c>. Writing the file is up to the caller.
/// </summary>
internal static partial class DataSchemaScaffold
{
    public const int MaxNameLength = 64;

    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // A file for people to read and edit: field names as written.
    };

    /// <summary>Letters, digits, <c>_</c> and <c>-</c>, starting with a letter or digit: a name that is safe as a file name everywhere.</summary>
    public static bool IsValidListName(string list) =>
        list.Length <= MaxNameLength && ListName().IsMatch(list);

    /// <summary>The schema for <paramref name="list"/> in <paramref name="data"/>.</summary>
    /// <exception cref="ArgumentException">
    /// The list name isn't <see cref="IsValidListName"/>, the data has no such list, it isn't a list, or it has no record
    /// with a field to infer from.
    /// </exception>
    public static DataSchemaScaffoldResult Infer(string list, JsonObject data)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(data);
        if (!IsValidListName(list))
        {
            throw new ArgumentException($"\"{list}\" can't be scaffolded: use letters, digits, _ and -, starting with a letter or digit, at most {MaxNameLength} characters. Write {DataSchemaFile.Folder}/<list>{DataSchemaFile.Suffix} by hand for other names.", nameof(list));
        }

        if (!data.TryGetPropertyValue(list, out var value))
        {
            var lists = data.Where(p => p.Value is JsonArray).Select(p => $"\"{p.Key}\"").ToList();
            throw new ArgumentException($"The sample has no list \"{list}\". {(lists.Count > 0 ? $"Lists: {string.Join(", ", lists)}." : "It has no lists.")}", nameof(list));
        }

        if (value is not JsonArray array)
        {
            throw new ArgumentException($"\"{list}\" in the sample isn't a list of records.", nameof(list));
        }

        var notes = new List<string>();
        var records = array.OfType<JsonObject>().ToList();
        if (records.Count < array.Count)
        {
            notes.Add($"{array.Count - records.Count} of the {array.Count} records aren't objects; they were skipped, and the data checks report them.");
        }

        var fields = Fields("", records, level: 0, notes);
        if (fields.Count == 0)
        {
            throw new ArgumentException($"\"{list}\" has no record with a field to infer a schema from.", nameof(list));
        }

        var schema = new JsonObject { ["name"] = list, ["fields"] = fields };
        var file = new ScaffoldFile($"{DataSchemaFile.Folder}/{list}{DataSchemaFile.Suffix}", schema.ToJsonString(Indented) + "\n");
        return new DataSchemaScaffoldResult(file, notes);
    }

    /// <summary>The fields of <paramref name="objects"/>, in the order they first appear.</summary>
    /// <param name="prefix">The path so far, e.g. <c>address.</c> or <c>rooms[].</c>; empty for a record.</param>
    /// <param name="level">How many <c>object</c>/<c>list</c> fields enclose these, as the validator counts them.</param>
    private static JsonObject Fields(string prefix, IReadOnlyList<JsonObject> objects, int level, List<string> notes)
    {
        var fields = new JsonObject();
        foreach (var name in objects.SelectMany(o => o.Select(p => p.Key)).Distinct(StringComparer.Ordinal))
        {
            var values = objects.Select(o => o.TryGetPropertyValue(name, out var v) ? v : null).OfType<JsonNode>().ToList();
            fields[name] = Field(prefix + name, values, level, notes);
        }

        return fields;
    }

    /// <summary>The definition for one field from its non-null values (no field is required, so nulls say nothing).</summary>
    private static JsonObject Field(string path, IReadOnlyList<JsonNode> values, int level, List<string> notes)
    {
        if (values.Count == 0)
        {
            notes.Add($"{path}: only null in the sample; typed text.");
            return Type("text");
        }

        var kinds = values.Select(Kind).Distinct(StringComparer.Ordinal).ToList();
        if (kinds.Count > 1)
        {
            notes.Add($"{path}: the sample mixes {string.Join(" and ", kinds)}; typed text, so the data checks report the other values.");
            return Type("text");
        }

        switch (kinds[0])
        {
            case "text":
                return Type(values.All(v => DataChecker.Mismatch(new DataField { Type = "date" }, v) is null) ? "date" : "text");
            case "number" or "boolean":
                return Type(kinds[0]);
            case "object" when values.All(v => ((JsonObject)v).ContainsKey("url")):
                if (values.Any(v => DataChecker.Mismatch(new DataField { Type = "image" }, v) is not null))
                {
                    notes.Add($"{path}: typed image, but some values aren't an image with a safe url (or have an alt that isn't text, or a width or height that isn't a number); the data checks report them.");
                }

                return Type("image");
        }

        if (level >= DataSchemaFile.MaxNesting)
        {
            notes.Add($"{path}: {(kinds[0] == "object" ? "an object" : "a list")} below {DataSchemaFile.MaxNesting} levels of object and list; typed text. Flatten it, or declare a simpler shape by hand.");
            return Type("text");
        }

        if (kinds[0] == "object")
        {
            return Container(path, ObjectFields(path + ".", values, level + 1, notes), notes);
        }

        // A list: its items are typed together. A list of objects is one level, its fields at the level of an object's.
        var arrays = values.Cast<JsonArray>().ToList();
        if (arrays.Any(a => a.Any(item => item is null)))
        {
            notes.Add($"{path}: the sample has null items; the data checks report them.");
        }

        var items = arrays.SelectMany(a => a).OfType<JsonNode>().ToList();
        if (items.Count == 0)
        {
            notes.Add($"{path}: always empty in the sample; items typed text.");
            return new JsonObject { ["type"] = "list", ["item"] = Type("text") };
        }

        var objectItems = items.All(i => i is JsonObject o && !o.ContainsKey("url"));
        var item = objectItems
            ? Container(path + "[]", ObjectFields(path + "[].", items, level + 1, notes), notes)
            : Field(path + "[]", items, level + 1, notes);
        return new JsonObject { ["type"] = "list", ["item"] = item };
    }

    private static JsonObject ObjectFields(string prefix, IReadOnlyList<JsonNode> values, int level, List<string> notes) =>
        Fields(prefix, values.Cast<JsonObject>().ToList(), level, notes);

    /// <summary>An <c>object</c> with its fields; <c>text</c> when it never has any, since an object needs at least one.</summary>
    private static JsonObject Container(string path, JsonObject fields, List<string> notes)
    {
        if (fields.Count == 0)
        {
            notes.Add($"{path}: always an empty object in the sample; typed text.");
            return Type("text");
        }

        return new JsonObject { ["type"] = "object", ["fields"] = fields };
    }

    private static JsonObject Type(string type) => new() { ["type"] = type };

    /// <summary>The kind of a JSON value in the format's words.</summary>
    private static string Kind(JsonNode value) => value switch
    {
        JsonObject => "object",
        JsonArray => "list",
        _ => value.GetValueKind() switch
        {
            JsonValueKind.String => "text",
            JsonValueKind.Number => "number",
            _ => "boolean",
        },
    };

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_-]*$")]
    private static partial Regex ListName();
}
