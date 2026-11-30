using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

/// <summary>Resolution order (spec §5.6) and one test per site.* problem code.</summary>
public class SiteResolverTests
{
    private static SiteResolution Resolve(string siteJson, RenderHarness? harness = null)
    {
        using var owned = harness is null ? new RenderHarness() : null;
        var theme = ThemeLoader.Load((harness ?? owned!).Theme.Root).Theme!;
        return SiteResolver.Resolve(theme, SiteLoader.Parse(siteJson).Site!);
    }

    private static (string Path, string Code)[] Problems(SiteResolution resolution) =>
        resolution.Problems.Select(p => (p.Path, p.Code)).ToArray();

    private static string? Field(SiteResolution resolution, string field) =>
        resolution.Site.Sections["hero"].Fields[field]?.GetValue<string>();

    [Test]
    public void Fields_resolve_site_then_theme_default_then_schema_default()
    {
        var empty = Resolve("{}");
        var site = Resolve("""{ "sections": { "hero": { "fields": { "headline": "Site headline" } } } }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Field(empty, "headline"), Is.EqualTo("Theme headline"), "theme default beats schema default");
            Assert.That(Field(empty, "cta"), Is.EqualTo("Browse"), "schema default when nothing else is set");
            Assert.That(Field(site, "headline"), Is.EqualTo("Site headline"), "site value beats theme default");
            Assert.That(Field(site, "cta"), Is.EqualTo("Browse"));
            Assert.That(Problems(site), Is.Empty);
        }
    }

    [Test]
    public void Variant_resolves_site_then_theme_default_then_first_variant()
    {
        using var themed = new RenderHarness().With("theme.json", RenderHarness.Manifest.Replace("\"hero\": {", "\"hero\": { \"variant\": \"full-bleed\","));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Resolve("{}").Site.Sections["hero"].Variant, Is.EqualTo("split"), "first variant");
            Assert.That(Resolve("{}", themed).Site.Sections["hero"].Variant, Is.EqualTo("full-bleed"), "theme default");
            Assert.That(Resolve("""{ "sections": { "hero": { "variant": "split" } } }""", themed).Site.Sections["hero"].Variant, Is.EqualTo("split"), "site value");
        }
    }

    [Test]
    public void Tokens_resolve_site_then_theme_default()
    {
        var resolution = Resolve("""{ "tokens": { "color.primary": "#0055AA" } }""");

        Assert.That(resolution.Site.Tokens, Is.EquivalentTo(new Dictionary<string, string>
        {
            ["color.primary"] = "#0055AA",
            ["density"] = "comfortable",
        }));
        Assert.That(Problems(resolution), Is.Empty);
    }

    [Test]
    public void Brand_values_are_passed_through()
    {
        var resolution = Resolve("""{ "brand": { "tagline": "Cars for everyone" } }""");
        Assert.That(resolution.Site.Brand["tagline"]!.GetValue<string>(), Is.EqualTo("Cars for everyone"));
    }

    [Test]
    public void Site_invalid_json()
    {
        var result = SiteLoader.Parse("{\n  \"tokens\": { \"a\": \"b\" },\n  \"brand\": {\n}");

        Assert.That(result.Site, Is.Null);
        Assert.That(result.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("site.json:4", ProblemCodes.SiteInvalidJson) }));
    }

    [Test]
    public void Site_unknown_token()
    {
        var resolution = Resolve("""{ "tokens": { "color.secondary": "#000" } }""");
        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownToken) }));
    }

    [TestCase("color.primary", "red", "#C8102E", TestName = "Site_invalid_token_value(color)")]
    [TestCase("color.primary", "#fff;}</style><script>", "#C8102E", TestName = "Site_invalid_token_value(markup)")]
    [TestCase("density", "roomy", "comfortable", TestName = "Site_invalid_token_value(not in options)")]
    public void Site_invalid_token_value_falls_back_to_the_theme_default(string token, string value, string expected)
    {
        var resolution = Resolve($$"""{ "tokens": { "{{token}}": "{{value}}" } }""");

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteInvalidTokenValue) }));
        Assert.That(resolution.Site.Tokens[token], Is.EqualTo(expected));
    }

    [TestCase("{}", TestName = "Site_missing_brand(absent)")]
    [TestCase("""{ "brand": { "logo": null } }""", TestName = "Site_missing_brand(null)")]
    public void Site_missing_brand(string siteJson)
    {
        using var harness = new RenderHarness().With("theme.json", RenderHarness.Manifest.Replace("\"brand\": {", "\"brand\": { \"logo\": { \"type\": \"image\", \"required\": true },"));
        Assert.That(Problems(Resolve(siteJson, harness)), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteMissingBrand) }));
    }

    [Test]
    public void Site_unknown_section()
    {
        var resolution = Resolve("""{ "sections": { "footer": { "variant": "plain" } } }""");
        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownSection) }));
    }

    [Test]
    public void Site_unknown_variant_falls_back()
    {
        var resolution = Resolve("""{ "sections": { "hero": { "variant": "centered" } } }""");

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownVariant) }));
        Assert.That(resolution.Site.Sections["hero"].Variant, Is.EqualTo("split"));
    }

    private const string HeroWithLink = """
        { "name": "hero", "variants": ["split"],
          "fields": { "headline": { "type": "text", "default": "H" }, "cta_link": { "type": "link", "default": "/inventory" } } }
        """;

    [TestCase("\"javascript:alert(1)\"", TestName = "Site_invalid_link(javascript)")]
    [TestCase("\"JAVASCRIPT:alert(1)\"", TestName = "Site_invalid_link(uppercase javascript)")]
    [TestCase("\"data:text/html,<script>alert(1)<\\/script>\"", TestName = "Site_invalid_link(data)")]
    [TestCase("\" javascript:alert(1)\"", TestName = "Site_invalid_link(leading space)")]
    [TestCase("42", TestName = "Site_invalid_link(not a string)")]
    [TestCase("{ \"url\": \"/a\" }", TestName = "Site_invalid_link(object)")]
    public void Site_invalid_link_falls_back_to_the_theme_value(string link)
    {
        using var harness = new RenderHarness().With("components/hero/hero.schema.json", HeroWithLink);

        var resolution = Resolve($$"""{ "sections": { "hero": { "fields": { "cta_link": {{link}} } } } }""", harness);

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteInvalidLink) }));
        Assert.That(Field(resolution, "cta_link"), Is.EqualTo("/inventory"));
    }

    [TestCase("https://example.com/sale")]
    [TestCase("/inventory?make=Example")]
    [TestCase("mailto:sales@example.com")]
    [TestCase("tel:+15551234567")]
    public void Safe_links_are_used(string link)
    {
        using var harness = new RenderHarness().With("components/hero/hero.schema.json", HeroWithLink);

        var resolution = Resolve($$"""{ "sections": { "hero": { "fields": { "cta_link": "{{link}}" } } } }""", harness);

        Assert.That(Problems(resolution), Is.Empty);
        Assert.That(Field(resolution, "cta_link"), Is.EqualTo(link));
    }

    [Test]
    public void Only_link_fields_are_checked_as_links()
    {
        using var harness = new RenderHarness().With("components/hero/hero.schema.json", HeroWithLink);

        var resolution = Resolve("""{ "sections": { "hero": { "fields": { "headline": "javascript: is just text here" } } } }""", harness);

        Assert.That(Problems(resolution), Is.Empty);
    }

    [Test]
    public void Resolved_values_are_copies_of_the_site_values()
    {
        var site = SiteLoader.Parse("""{ "sections": { "hero": { "fields": { "headline": "A" } } } }""").Site!;
        using var harness = new RenderHarness();
        var resolved = SiteResolver.Resolve(ThemeLoader.Load(harness.Theme.Root).Theme!, site).Site;

        Assert.That(resolved.Sections["hero"].Fields["headline"], Is.Not.SameAs(site.Sections["hero"].Fields["headline"]));
        Assert.That(JsonNode.DeepEquals(resolved.Sections["hero"].Fields["headline"], site.Sections["hero"].Fields["headline"]), Is.True);
    }
}
