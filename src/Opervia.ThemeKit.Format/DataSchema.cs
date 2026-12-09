namespace Opervia.ThemeKit.Format;

/// <summary>
/// <c>data/&lt;list&gt;.schema.json</c> (decision 0006): what a record in the data list <c>&lt;list&gt;</c> holds. Optional;
/// a contract and a check, never a converter: schemas don't change what renders.
/// </summary>
internal sealed record DataSchema
{
    /// <summary>Must equal the file name, e.g. <c>properties</c> for <c>data/properties.schema.json</c>.</summary>
    public string? Name { get; init; }

    /// <summary>Optional: the field record layouts look records up by; a <c>text</c> or <c>number</c> field.</summary>
    public string? Key { get; init; }

    public IReadOnlyDictionary<string, DataField> Fields { get; init; } = new Dictionary<string, DataField>();
}

/// <summary>
/// One field of a data record, e.g. <c>"price": { "type": "number" }</c> or
/// <c>"address": { "type": "object", "fields": { … } }</c>.
/// </summary>
internal sealed record DataField
{
    /// <summary>One of <see cref="DataSchemaFile.Types"/>; checked by the validator.</summary>
    public string? Type { get; init; }

    public bool Required { get; init; }

    /// <summary>For <c>choice</c>: the allowed values.</summary>
    public IReadOnlyList<string>? Options { get; init; }

    /// <summary>For <c>text</c>: the most characters a value should have.</summary>
    public int? MaxLength { get; init; }

    /// <summary>For <c>object</c>: its named fields.</summary>
    public IReadOnlyDictionary<string, DataField>? Fields { get; init; }

    /// <summary>For <c>list</c>: the definition of one item, of any type.</summary>
    public DataField? Item { get; init; }
}

/// <summary>A schema file as loaded: <see cref="Schema"/> is null when the file couldn't be read (already reported).</summary>
/// <param name="List">The list name from the file name, e.g. <c>properties</c>.</param>
/// <param name="Path">e.g. <c>data/properties.schema.json</c>.</param>
internal sealed record DataSchemaFile(string List, string Path, DataSchema? Schema)
{
    public const string Folder = "data";
    public const string Suffix = ".schema.json";

    /// <summary>The field types a data schema may use.</summary>
    public static IReadOnlySet<string> Types { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "text", "markdown", "number", "boolean", "choice", "link", "image", "color", "date", "object", "list",
    };

    /// <summary>The types that hold other fields; at most two levels of them below the record.</summary>
    public static bool IsContainer(string? type) => type is "object" or "list";

    /// <summary>The most levels of <c>object</c> and <c>list</c> below the record.</summary>
    public const int MaxNesting = 2;
}
