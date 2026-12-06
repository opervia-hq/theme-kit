using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// Everything the renderer needs about one site, already resolved: final token values, brand values,
/// and each section's variant and fields. <see cref="SiteResolver"/> builds one from <c>site.json</c>;
/// any other host can build its own. The renderer still re-checks token values and the URL before using them.
/// </summary>
/// <param name="Url">
/// The site's origin, e.g. <c>https://www.example.com</c>, as templates read it in <c>site.url</c> and the
/// <c>absolute_url</c> filter uses it. Supplied by the host (<see cref="UrlRules.TryGetOrigin"/>), never read from
/// <c>site.json</c>; null when there is none.
/// </param>
public sealed record ResolvedSite(
    IReadOnlyDictionary<string, string> Tokens,
    IReadOnlyDictionary<string, JsonNode?> Brand,
    IReadOnlyDictionary<string, ResolvedSection> Sections,
    string? Url = null);

/// <summary>A section's final variant and field values.</summary>
public sealed record ResolvedSection(string Variant, IReadOnlyDictionary<string, JsonNode?> Fields);

/// <summary>Result of <see cref="SiteResolver.Resolve"/>: always a usable site, plus any problems with the site's values.</summary>
public sealed record SiteResolution(ResolvedSite Site, IReadOnlyList<Problem> Problems);
