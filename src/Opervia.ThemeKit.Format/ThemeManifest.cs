using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary><c>theme.json</c>: the theme's design contract (spec §5.2).</summary>
internal sealed record ThemeManifest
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
internal sealed record TokenDefinition
{
    /// <summary><c>color</c>, <c>length</c>, <c>font</c> or <c>choice</c>; checked by the validator, not the loader.</summary>
    public string? Type { get; init; }
    public string? Default { get; init; }
    /// <summary>Each written as a string (<c>"Inter"</c>) or, for <c>font</c> tokens, an object with files.</summary>
    public IReadOnlyList<TokenOption>? Options { get; init; }
}

/// <summary>
/// A token option: <c>"Inter"</c>, or for a <c>font</c> token
/// <c>{ "name": "Oswald", "fallback": "sans-serif", "files": [ { "path": "fonts/oswald-700.woff2", "weight": 700 } ] }</c>.
/// </summary>
[System.Text.Json.Serialization.JsonConverter(typeof(TokenOptionConverter))]
internal sealed record TokenOption
{
    /// <summary>The option's value: what the token's <c>default</c> and site values name.</summary>
    public string? Name { get; init; }
    /// <summary>For fonts: <c>serif</c>, <c>sans-serif</c> or <c>monospace</c>; null means <c>sans-serif</c>.</summary>
    public string? Fallback { get; init; }
    /// <summary>For fonts: <c>.woff2</c> files in <c>assets/</c>, one <c>@font-face</c> rule each.</summary>
    public IReadOnlyList<FontFile>? Files { get; init; }
    /// <summary>True when the option was written as an object rather than a string.</summary>
    internal bool IsObject { get; init; }

    public static implicit operator TokenOption(string name) => new() { Name = name };

    public override string ToString() => Name ?? "";
}

/// <summary>A font file of a <see cref="TokenOption"/>, e.g. <c>{ "path": "fonts/oswald-700.woff2", "weight": 700, "style": "normal" }</c>.</summary>
internal sealed record FontFile
{
    /// <summary>Relative to <c>assets/</c>, forward slashes.</summary>
    public string? Path { get; init; }
    /// <summary>1 to 1000; null means 400.</summary>
    public int? Weight { get; init; }
    /// <summary><c>normal</c> or <c>italic</c>; null means <c>normal</c>.</summary>
    public string? Style { get; init; }
}

/// <summary>A brand slot, e.g. <c>"logo": { "type": "image", "required": true }</c>.</summary>
internal sealed record BrandFieldDefinition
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

internal sealed record Guardrails
{
    /// <summary>Contrast level, e.g. <c>AA</c>.</summary>
    public string? Contrast { get; init; }
}
