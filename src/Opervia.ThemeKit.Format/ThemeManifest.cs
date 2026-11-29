using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary><c>theme.json</c>: the theme's design contract (spec §5.2).</summary>
public sealed record ThemeManifest
{
    public int? FormatVersion { get; init; }
    public string? Name { get; init; }
    public string? Version { get; init; }
    public IReadOnlyDictionary<string, TokenDefinition> Tokens { get; init; } = new Dictionary<string, TokenDefinition>();
    public IReadOnlyDictionary<string, BrandFieldDefinition> Brand { get; init; } = new Dictionary<string, BrandFieldDefinition>();
    public IReadOnlyDictionary<string, SectionValues> Defaults { get; init; } = new Dictionary<string, SectionValues>();
    public Guardrails? Guardrails { get; init; }
}

/// <summary>A design token, e.g. <c>"color.primary": { "type": "color", "default": "#C8102E" }</c>.</summary>
public sealed record TokenDefinition
{
    /// <summary><c>color</c>, <c>length</c>, <c>font</c> or <c>choice</c>; checked by the validator, not the loader.</summary>
    public string? Type { get; init; }
    public string? Default { get; init; }
    public IReadOnlyList<string>? Options { get; init; }
}

/// <summary>A brand slot, e.g. <c>"logo": { "type": "image", "required": true }</c>.</summary>
public sealed record BrandFieldDefinition
{
    public string? Type { get; init; }
    public bool Required { get; init; }
    public int? MaxLength { get; init; }
}

/// <summary>A section's chosen variant and field values (theme defaults, and later site values).</summary>
public sealed record SectionValues
{
    public string? Variant { get; init; }
    public IReadOnlyDictionary<string, JsonNode?> Fields { get; init; } = new Dictionary<string, JsonNode?>();
}

public sealed record Guardrails
{
    /// <summary>Contrast level, e.g. <c>AA</c>.</summary>
    public string? Contrast { get; init; }
}
