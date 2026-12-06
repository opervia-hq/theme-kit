using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// Single-site resolution (spec §5.6), the only resolution logic in this repo:
/// for each section, site value → theme <c>defaults</c> → schema default;
/// variant: site → theme default → first variant; tokens: site → theme default.
/// A site value that fails a check is reported and replaced by the next value in that order.
/// </summary>
public static class SiteResolver
{
    /// <param name="sitePath">Path used in problems, e.g. the site file's name.</param>
    public static SiteResolution Resolve(Theme theme, SiteConfig site, string sitePath = SiteLoader.DefaultFileName)
    {
        var problems = new List<Problem>();
        var tokens = ResolveTokens(theme.Manifest, site, sitePath, problems);
        var brand = ResolveBrand(theme.Manifest, site, sitePath, problems);
        var sections = ResolveSections(theme, site, sitePath, problems);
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

    private static Dictionary<string, ResolvedSection> ResolveSections(Theme theme, SiteConfig site, string sitePath, List<Problem> problems)
    {
        foreach (var name in site.Sections.Keys)
        {
            if (!theme.Components.ContainsKey(name))
            {
                Add(problems, sitePath, ProblemCodes.SiteUnknownSection, $"sections.{name}: the theme has no component \"{name}\".");
            }
        }

        var sections = new Dictionary<string, ResolvedSection>(StringComparer.Ordinal);
        foreach (var (name, component) in theme.Components)
        {
            if (component.Schema is not { Variants.Count: > 0 } schema)
            {
                continue; // Reported by the validator (component.missing_schema / missing_variants).
            }

            site.Sections.TryGetValue(name, out var siteValues);
            theme.Manifest.Defaults.TryGetValue(name, out var themeValues);

            var variant = schema.Variants[0];
            if (themeValues?.Variant is { } themeVariant && schema.Variants.Contains(themeVariant))
            {
                variant = themeVariant;
            }

            if (siteValues?.Variant is { } siteVariant)
            {
                if (schema.Variants.Contains(siteVariant))
                {
                    variant = siteVariant;
                }
                else
                {
                    Add(problems, sitePath, ProblemCodes.SiteUnknownVariant, $"sections.{name}.variant: component \"{name}\" has no variant \"{siteVariant}\"; using \"{variant}\".");
                }
            }

            var fields = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            foreach (var (fieldName, field) in schema.Fields)
            {
                if (field.Default is not null)
                {
                    fields[fieldName] = field.Default.DeepClone();
                }
            }

            foreach (var layer in new[] { themeValues, siteValues })
            {
                foreach (var (fieldName, value) in layer?.Fields ?? new Dictionary<string, JsonNode?>())
                {
                    if (layer != siteValues || !schema.Fields.TryGetValue(fieldName, out var field))
                    {
                        fields[fieldName] = value?.DeepClone();
                    }
                    else if (field.Type == "link" && !IsSafeLink(value))
                    {
                        Add(problems, sitePath, ProblemCodes.SiteInvalidLink, $"sections.{name}.fields.{fieldName}: links must be relative or use http, https, mailto or tel, found {value?.ToJsonString() ?? "null"}; using the theme's value.");
                    }
                    else if (field.Type == "list")
                    {
                        if (ResolveList($"sections.{name}.fields.{fieldName}", field, value, sitePath, problems) is { } list)
                        {
                            fields[fieldName] = list;
                        }
                    }
                    else
                    {
                        fields[fieldName] = value?.DeepClone();
                    }
                }
            }

            sections[name] = new ResolvedSection(variant, fields);
        }

        return sections;
    }

    /// <summary>
    /// A site's value for a <c>list</c> field: an array of objects, cut to <c>maxItems</c>, with each item's unsafe
    /// links left out. Null when it isn't an array of objects, so the theme's value is used.
    /// </summary>
    private static JsonArray? ResolveList(string where, FieldDefinition field, JsonNode? value, string sitePath, List<Problem> problems)
    {
        if (value is not JsonArray items)
        {
            Add(problems, sitePath, ProblemCodes.SiteInvalidList, $"{where}: a list must be an array of objects, found {Kind(value)}; using the theme's value.");
            return null;
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (items[i] is not JsonObject)
            {
                Add(problems, sitePath, ProblemCodes.SiteInvalidList, $"{where}[{i}]: a list item must be an object, found {Kind(items[i])}; using the theme's value.");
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
