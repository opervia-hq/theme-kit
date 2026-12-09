using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary><c>components/&lt;name&gt;/&lt;name&gt;.schema.json</c> (spec §5.3).</summary>
internal sealed record ComponentSchema
{
    public string? Name { get; init; }
    public IReadOnlyList<string> Variants { get; init; } = [];
    public IReadOnlyDictionary<string, FieldDefinition> Fields { get; init; } = new Dictionary<string, FieldDefinition>();
}

/// <summary>A component field, e.g. <c>"headline": { "type": "text", "maxLength": 70, "default": "Welcome" }</c>.</summary>
internal sealed record FieldDefinition
{
    /// <summary><c>text</c>, <c>richtext</c>, <c>number</c>, <c>boolean</c>, <c>choice</c>, <c>link</c>, <c>image</c>, <c>color</c> or <c>list</c>; checked by the validator.</summary>
    public string? Type { get; init; }
    public int? MaxLength { get; init; }
    /// <summary>Any JSON value; its shape depends on <see cref="Type"/>.</summary>
    public JsonNode? Default { get; init; }
    public IReadOnlyList<string>? Options { get; init; }
    /// <summary>For <c>image</c> fields: <c>required</c> when alt text must be supplied.</summary>
    public string? Alt { get; init; }
    /// <summary>For <c>list</c> fields: the fields of one item, any type except <c>list</c>.</summary>
    public IReadOnlyDictionary<string, FieldDefinition>? Item { get; init; }
    /// <summary>For <c>list</c> fields: the most items a site may give, at least 1. Extra items are dropped.</summary>
    public int? MaxItems { get; init; }
}

/// <summary>A component folder: its template and schema, either of which may be missing.</summary>
internal sealed record Component(
    string Name,
    string? TemplatePath,
    string? Template,
    string? SchemaPath,
    ComponentSchema? Schema);
