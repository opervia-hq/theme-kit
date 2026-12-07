using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// Single-site resolution (spec §5.6), the only resolution logic in this repo:
/// for each section field, and its variant, site <c>sections.&lt;id&gt;</c> → site <c>sections.&lt;name&gt;</c> →
/// theme <c>defaults.&lt;id&gt;</c> → theme <c>defaults.&lt;name&gt;</c> → schema default (first variant); without an
/// id, the same without the id steps. Tokens: site → theme default.
/// A site value that fails a check is reported and replaced by the next value in that order.
/// </summary>
public static class SiteResolver
{
    private static readonly IReadOnlyDictionary<string, string> NoSectionIds = new Dictionary<string, string>();

    /// <param name="sitePath">Path used in problems, e.g. the site file's name.</param>
    /// <param name="sectionIds">
    /// The section ids the theme's templates use, each with the component it places (<c>ThemeRenderer.SectionIds</c>).
    /// Each is resolved as its own entry in <see cref="ResolvedSite.Sections"/>, and may be a key in the site's
    /// <c>sections</c>. Without them, only component names are.
    /// </param>
    public static SiteResolution Resolve(Theme theme, SiteConfig site, string sitePath = SiteLoader.DefaultFileName, IReadOnlyDictionary<string, string>? sectionIds = null)
    {
        var problems = new List<Problem>();
        var tokens = ResolveTokens(theme.Manifest, site, sitePath, problems);
        var brand = ResolveBrand(theme.Manifest, site, sitePath, problems);
        var sections = ResolveSections(theme, site, sectionIds ?? NoSectionIds, sitePath, problems);
        return new SiteResolution(new ResolvedSite(tokens, brand, sections), problems);
    }

    private static Dictionary<string, string> ResolveTokens(ThemeManifest manifest, SiteConfig site, string sitePath, List<Problem> problems)
    {
        foreach (var name in site.Tokens.Keys)
        {
            if (!manifest.Tokens.ContainsKey(name))
            {
                Add(problems, sitePath, ProblemCodes.SiteUnknownToken, $"tokens.{name}: the theme has no token \"{name}\".");
            }
        }

        var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, token) in manifest.Tokens)
        {
            if (site.Tokens.TryGetValue(name, out var value) && token.Type is { } type)
            {
                if (TokenValues.IsWellFormed(type, value) && TokenValues.IsInOptions(token, value))
                {
                    tokens[name] = value;
                    continue;
                }

                Add(problems, sitePath, ProblemCodes.SiteInvalidTokenValue, $"tokens.{name}: \"{value}\" is not a valid {type}{(token.Options is { } o ? $" (one of {string.Join(", ", o)})" : "")}; using the theme default.");
            }

            if (token.Default is { } fallback)
            {
                tokens[name] = fallback;
            }
        }

        return tokens;
    }

    private static Dictionary<string, JsonNode?> ResolveBrand(ThemeManifest manifest, SiteConfig site, string sitePath, List<Problem> problems)
    {
        foreach (var (name, slot) in manifest.Brand)
        {
            if (slot.Required && (!site.Brand.TryGetValue(name, out var value) || value is null))
            {
                Add(problems, sitePath, ProblemCodes.SiteMissingBrand, $"brand.{name} is required by the theme.");
            }
        }

        return site.Brand.ToDictionary(pair => pair.Key, pair => pair.Value?.DeepClone(), StringComparer.Ordinal);
    }

    /// <summary>One level of the resolution order: a variant (null when it gives none) and field values.</summary>
    private sealed record Layer(string? Variant, IReadOnlyDictionary<string, JsonNode?> Fields);

    private static readonly Layer EmptyLayer = new(null, new Dictionary<string, JsonNode?>());

    private static Dictionary<string, ResolvedSection> ResolveSections(Theme theme, SiteConfig site, IReadOnlyDictionary<string, string> sectionIds, string sitePath, List<Problem> problems)
    {
        // Check each site entry once, so a problem is reported once however many placements use it.
        var siteLayers = new Dictionary<string, Layer>(StringComparer.Ordinal);
        foreach (var (key, values) in site.Sections)
        {
            var component = theme.Components.ContainsKey(key) ? key : sectionIds.GetValueOrDefault(key);
            if (component is null || !theme.Components.ContainsKey(component))
            {
                Add(problems, sitePath, ProblemCodes.SiteUnknownSection, $"sections.{key}: the theme has no component or section id \"{key}\".");
            }
            else if (theme.Components[component].Schema is { Variants.Count: > 0 } schema)
            {
                siteLayers[key] = CheckSiteValues(key, component, schema, values, sitePath, problems);
            }
        }

        Layer Site(string key) => siteLayers.GetValueOrDefault(key) ?? EmptyLayer;

        // Theme defaults are the theme author's; a variant they don't have is reported when the theme is checked.
        Layer Theme(string key, ComponentSchema schema) => theme.Manifest.Defaults.TryGetValue(key, out var values)
            ? new Layer(values.Variant is { } v && schema.Variants.Contains(v) ? v : null, values.Fields)
            : EmptyLayer;

        var sections = new Dictionary<string, ResolvedSection>(StringComparer.Ordinal);
        foreach (var (name, component) in theme.Components)
        {
            if (component.Schema is { Variants.Count: > 0 } schema) // Otherwise reported by the validator.
            {
                sections[name] = Merge(schema, [Theme(name, schema), Site(name)]);
            }
        }

        foreach (var (id, name) in sectionIds)
        {
            if (theme.Components.GetValueOrDefault(name)?.Schema is { Variants.Count: > 0 } schema)
            {
                sections[id] = Merge(schema, [Theme(name, schema), Theme(id, schema), Site(name), Site(id)]);
            }
        }

        return sections;
    }

    /// <summary>The schema's defaults, then each layer from lowest to highest; a later layer's value wins.</summary>
    private static ResolvedSection Merge(ComponentSchema schema, Layer[] layers)
    {
        var variant = schema.Variants[0];
        var fields = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var (fieldName, field) in schema.Fields)
        {
            if (field.Default is not null)
            {
                fields[fieldName] = field.Default.DeepClone();
            }
        }

        foreach (var layer in layers)
        {
            variant = layer.Variant ?? variant;
            foreach (var (fieldName, value) in layer.Fields)
            {
                fields[fieldName] = value?.DeepClone();
            }
        }

        return new ResolvedSection(variant, fields);
    }

    /// <summary>A site entry's values with every value that fails a check reported and left out.</summary>
    /// <param name="key">The entry's key in <c>sections</c>: a component name or a section id.</param>
    private static Layer CheckSiteValues(string key, string component, ComponentSchema schema, SectionValues values, string sitePath, List<Problem> problems)
    {
        string? variant = null;
        if (values.Variant is { } siteVariant)
        {
            if (schema.Variants.Contains(siteVariant))
            {
                variant = siteVariant;
            }
            else
            {
                Add(problems, sitePath, ProblemCodes.SiteUnknownVariant, $"sections.{key}.variant: component \"{component}\" has no variant \"{siteVariant}\"; using the next variant in the resolution order.");
            }
        }

        foreach (var unknown in UnknownField.Find(schema, values.Fields))
        {
            problems.Add(new Problem(sitePath, ProblemCodes.SiteUnknownField, unknown.Message($"sections.{key}", component), ProblemSeverity.Warning));
        }

        var fields = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var (fieldName, value) in values.Fields)
        {
            if (!schema.Fields.TryGetValue(fieldName, out var field))
            {
                // Reported above as site.unknown_field; still passed on, as before that warning existed (format v1 is frozen).
                fields[fieldName] = value?.DeepClone();
            }
            else if (field.Type == "link" && !IsSafeLink(value))
            {
                Add(problems, sitePath, ProblemCodes.SiteInvalidLink, $"sections.{key}.fields.{fieldName}: links must be relative or use http, https, mailto or tel, found {value?.ToJsonString() ?? "null"}; using the next value in the resolution order.");
            }
            else if (field.Type == "list")
            {
                if (ResolveList($"sections.{key}.fields.{fieldName}", field, value, sitePath, problems) is { } list)
                {
                    fields[fieldName] = list;
                }
            }
            else
            {
                fields[fieldName] = value?.DeepClone();
            }
        }

        return new Layer(variant, fields);
    }

    /// <summary>
    /// A site's value for a <c>list</c> field: an array of objects, cut to <c>maxItems</c>, with each item's unsafe
    /// links left out. Null when it isn't an array of objects, so the theme's value is used.
    /// </summary>
    private static JsonArray? ResolveList(string where, FieldDefinition field, JsonNode? value, string sitePath, List<Problem> problems)
    {
        if (value is not JsonArray items)
        {
            Add(problems, sitePath, ProblemCodes.SiteInvalidList, $"{where}: a list must be an array of objects, found {Kind(value)}; using the next value in the resolution order.");
            return null;
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (items[i] is not JsonObject)
            {
                Add(problems, sitePath, ProblemCodes.SiteInvalidList, $"{where}[{i}]: a list item must be an object, found {Kind(items[i])}; using the next value in the resolution order.");
                return null;
            }
        }

        var count = items.Count;
        if (field.MaxItems is { } max and >= 1 && count > max)
        {
            problems.Add(new Problem(sitePath, ProblemCodes.SiteListTooLong, $"{where}: {count} items, but the theme allows at most {max}; using the first {max}.", ProblemSeverity.Warning));
            count = max;
        }

        var list = new JsonArray();
        for (var i = 0; i < count; i++)
        {
            var item = (JsonObject)items[i]!.DeepClone();
            foreach (var (itemName, itemField) in field.Item ?? new Dictionary<string, FieldDefinition>())
            {
                if (itemField.Type == "link" && item.TryGetPropertyValue(itemName, out var link) && !IsSafeLink(link))
                {
                    Add(problems, sitePath, ProblemCodes.SiteInvalidLink, $"{where}[{i}].{itemName}: links must be relative or use http, https, mailto or tel, found {link?.ToJsonString() ?? "null"}; leaving it out of the item.");
                    item.Remove(itemName);
                }
            }

            list.Add(item);
        }

        return list;
    }

    private static string Kind(JsonNode? value) => value switch
    {
        null => "null",
        JsonObject => "an object",
        JsonArray => "an array",
        _ => value.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.String => "a string",
            System.Text.Json.JsonValueKind.Number => "a number",
            _ => "a boolean",
        },
    };

    private static bool IsSafeLink(JsonNode? value) =>
        value is JsonValue text && text.TryGetValue<string>(out var url) && UrlRules.IsSafe(url);

    private static void Add(List<Problem> problems, string path, string code, string message) =>
        problems.Add(new Problem(path, code, message));
}
