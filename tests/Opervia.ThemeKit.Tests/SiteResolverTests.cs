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

    [TestCase("""{ "tokens": { "color.primary": 5 } }""",
        "$.tokens['color.primary'] must be text, found a number (5).", TestName = "Site_wrong_type_message(token value)")]
    [TestCase("""{ "sections": { "hero": { "variant": true } } }""",
        "$.sections.hero.variant must be text, found true.", TestName = "Site_wrong_type_message(section variant)")]
    [TestCase("""{ "sections": { "home-top": { "fields": [ "headline" ] } } }""",
        "$.sections.home-top.fields must be an object, found a list.", TestName = "Site_wrong_type_message(section fields under an id)")]
    [TestCase("""{ "sections": [] }""",
        "$.sections must be an object, found a list.", TestName = "Site_wrong_type_message(sections)")]
    public void Site_wrong_type_message(string json, string message)
    {
        var result = SiteLoader.Parse(json);

        Assert.That(result.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("site.json:1", ProblemCodes.SiteInvalidJson) }));
        Assert.That(result.Problems[0].Message, Is.EqualTo(message));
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

    // list fields

    private const string HeroWithNav = """
        { "name": "hero", "variants": ["split"],
          "fields": {
            "headline": { "type": "text", "default": "H" },
            "nav": { "type": "list", "maxItems": 3,
                     "item": { "label": { "type": "text" }, "link": { "type": "link" } },
                     "default": [ { "label": "Inventory", "link": "/listing" } ] } } }
        """;

    private static SiteResolution ResolveNav(string nav, string schema = HeroWithNav)
    {
        using var harness = new RenderHarness().With("components/hero/hero.schema.json", schema);
        return Resolve($$"""{ "sections": { "hero": { "fields": { "nav": {{nav}} } } } }""", harness);
    }

    private static string? Nav(SiteResolution resolution) => resolution.Site.Sections["hero"].Fields["nav"]?.ToJsonString();

    private static string[] Messages(SiteResolution resolution) => resolution.Problems.Select(p => p.Message).ToArray();

    [Test]
    public void A_site_list_replaces_the_theme_list()
    {
        var resolution = ResolveNav("""[ { "label": "New", "link": "/new" }, { "label": "Used", "link": "https://example.com/used" } ]""");

        Assert.That(Problems(resolution), Is.Empty);
        Assert.That(Nav(resolution), Is.EqualTo("""[{"label":"New","link":"/new"},{"label":"Used","link":"https://example.com/used"}]"""));
    }

    [Test]
    public void Without_a_site_list_the_schema_default_is_used()
    {
        using var harness = new RenderHarness().With("components/hero/hero.schema.json", HeroWithNav);
        Assert.That(Nav(Resolve("{}", harness)), Is.EqualTo("""[{"label":"Inventory","link":"/listing"}]"""));
    }

    [Test]
    public void An_empty_site_list_is_kept()
    {
        var resolution = ResolveNav("[]");

        Assert.That(Problems(resolution), Is.Empty);
        Assert.That(Nav(resolution), Is.EqualTo("[]"));
    }

    [Test]
    public void Item_values_are_used_as_given()
    {
        // Unknown item properties are kept (with a site.unknown_field warning) and missing ones are not filled in, like section fields.
        var resolution = ResolveNav("""[ { "label": "A", "badge": "new" }, { } ]""");

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownField) }));
        Assert.That(Nav(resolution), Is.EqualTo("""[{"label":"A","badge":"new"},{}]"""));
    }

    [TestCase("\"Inventory\"", "a string", TestName = "Site_invalid_list(string)")]
    [TestCase("{ \"label\": \"A\" }", "an object", TestName = "Site_invalid_list(object)")]
    [TestCase("null", "null", TestName = "Site_invalid_list(null)")]
    [TestCase("3", "a number", TestName = "Site_invalid_list(number)")]
    [TestCase("true", "a boolean", TestName = "Site_invalid_list(boolean)")]
    [TestCase("[ { \"label\": \"A\" }, \"B\" ]", "a string", TestName = "Site_invalid_list(item is a string)")]
    [TestCase("[ { \"label\": \"A\" }, null ]", "null", TestName = "Site_invalid_list(item is null)")]
    [TestCase("[ [ { \"label\": \"A\" } ] ]", "an array", TestName = "Site_invalid_list(item is an array)")]
    public void Site_invalid_list_falls_back_to_the_theme_value(string nav, string found)
    {
        var resolution = ResolveNav(nav);

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteInvalidList) }));
        Assert.That(Messages(resolution)[0], Does.StartWith("sections.hero.fields.nav").And.Contain($"found {found};"));
        Assert.That(Nav(resolution), Is.EqualTo("""[{"label":"Inventory","link":"/listing"}]"""));
    }

    [Test]
    public void Site_invalid_list_names_the_item()
    {
        var resolution = ResolveNav("""[ { "label": "A" }, { "label": "B" }, 7 ]""");
        Assert.That(Messages(resolution)[0], Does.StartWith("sections.hero.fields.nav[2]: "));
    }

    [Test]
    public void Site_invalid_list_falls_back_to_the_theme_defaults_value()
    {
        using var harness = new RenderHarness()
            .With("components/hero/hero.schema.json", HeroWithNav)
            .With("theme.json", RenderHarness.Manifest.Replace("\"headline\": \"Theme headline\"", "\"nav\": [ { \"label\": \"Theme\" } ]"));

        var resolution = Resolve("""{ "sections": { "hero": { "fields": { "nav": "x" } } } }""", harness);

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteInvalidList) }));
        Assert.That(Nav(resolution), Is.EqualTo("""[{"label":"Theme"}]"""));
    }

    [Test]
    public void Site_list_too_long_is_a_warning_and_keeps_the_first_items()
    {
        var resolution = ResolveNav("""[ { "label": "1" }, { "label": "2" }, { "label": "3" }, { "label": "4" }, { "label": "5" } ]""");

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteListTooLong) }));
        Assert.That(resolution.Problems[0].Severity, Is.EqualTo(ProblemSeverity.Warning));
        Assert.That(Messages(resolution)[0], Does.StartWith("sections.hero.fields.nav: 5 items").And.Contain("at most 3"));
        Assert.That(Nav(resolution), Is.EqualTo("""[{"label":"1"},{"label":"2"},{"label":"3"}]"""));
    }

    [Test]
    public void A_list_of_exactly_max_items_is_not_too_long()
    {
        var resolution = ResolveNav("""[ { "label": "1" }, { "label": "2" }, { "label": "3" } ]""");

        Assert.That(Problems(resolution), Is.Empty);
        Assert.That(resolution.Site.Sections["hero"].Fields["nav"]!.AsArray(), Has.Count.EqualTo(3));
    }

    [Test]
    public void Without_max_items_any_length_is_kept()
    {
        var items = string.Join(", ", Enumerable.Range(1, 50).Select(i => $$"""{ "label": "{{i}}" }"""));
        var resolution = ResolveNav($"[ {items} ]", HeroWithNav.Replace("\"maxItems\": 3,", "", StringComparison.Ordinal));

        Assert.That(Problems(resolution), Is.Empty);
        Assert.That(resolution.Site.Sections["hero"].Fields["nav"]!.AsArray(), Has.Count.EqualTo(50));
    }

    [TestCase("\"javascript:alert(1)\"", TestName = "Site_invalid_link_in_a_list_item(javascript)")]
    [TestCase("\"data:text/html,x\"", TestName = "Site_invalid_link_in_a_list_item(data)")]
    [TestCase("42", TestName = "Site_invalid_link_in_a_list_item(not a string)")]
    [TestCase("null", TestName = "Site_invalid_link_in_a_list_item(null)")]
    public void Site_invalid_link_in_a_list_item_leaves_the_link_out(string link)
    {
        var resolution = ResolveNav($$"""[ { "label": "A", "link": "/a" }, { "label": "B", "link": "/b" }, { "label": "C", "link": {{link}} } ]""");

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteInvalidLink) }));
        Assert.That(Messages(resolution)[0], Does.StartWith("sections.hero.fields.nav[2].link: "));
        Assert.That(Nav(resolution), Is.EqualTo("""[{"label":"A","link":"/a"},{"label":"B","link":"/b"},{"label":"C"}]"""));
    }

    [Test]
    public void Links_in_dropped_items_are_not_reported()
    {
        var resolution = ResolveNav("""[ { "label": "1" }, { "label": "2" }, { "label": "3" }, { "label": "4", "link": "javascript:alert(1)" } ]""");
        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteListTooLong) }));
    }

    [Test]
    public void Only_link_item_fields_are_checked_as_links()
    {
        var schema = HeroWithNav.Replace("\"label\": { \"type\": \"text\" }", "\"label\": { \"type\": \"text\" }, \"note\": { \"type\": \"richtext\" }, \"size\": { \"type\": \"choice\", \"options\": [\"s\"] }", StringComparison.Ordinal);
        var resolution = ResolveNav("""[ { "label": "javascript:1", "note": "javascript:2", "size": "javascript:3", "other": "javascript:4" } ]""", schema);

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownField) }), "\"other\" is not declared; no link problems");
        Assert.That(Nav(resolution), Is.EqualTo("""[{"label":"javascript:1","note":"javascript:2","size":"javascript:3","other":"javascript:4"}]"""));
    }

    [Test]
    public void Resolved_list_items_are_copies_of_the_site_values()
    {
        var site = SiteLoader.Parse("""{ "sections": { "hero": { "fields": { "nav": [ { "label": "A", "link": "javascript:x" } ] } } } }""").Site!;
        using var harness = new RenderHarness().With("components/hero/hero.schema.json", HeroWithNav);
        SiteResolver.Resolve(ThemeLoader.Load(harness.Theme.Root).Theme!, site);

        Assert.That(site.Sections["hero"].Fields["nav"]!.ToJsonString(), Is.EqualTo("""[{"label":"A","link":"javascript:x"}]"""), "the site's own value is not changed");
    }

    // Section ids

    private static readonly Dictionary<string, string> HomeTop = new() { ["home-top"] = "hero" };

    private static SiteResolution ResolveWithIds(string siteJson, string? themeDefaults = null, IReadOnlyDictionary<string, string>? ids = null)
    {
        using var harness = new RenderHarness();
        if (themeDefaults is not null)
        {
            harness.With("theme.json", RenderHarness.Manifest.Replace("""
                "defaults": { "hero": { "fields": { "headline": "Theme headline" } } }
                """.Trim(), $$"""
                "defaults": { {{themeDefaults}} }
                """.Trim(), StringComparison.Ordinal));
        }

        var theme = ThemeLoader.Load(harness.Theme.Root).Theme!;
        return SiteResolver.Resolve(theme, SiteLoader.Parse(siteJson).Site!, sectionIds: ids ?? HomeTop);
    }

    private static string Headline(SiteResolution resolution, string key) => resolution.Site.Sections[key].Fields["headline"]!.GetValue<string>();

    [Test]
    public void The_test_manifest_has_the_defaults_these_tests_replace()
    {
        Assert.That(RenderHarness.Manifest, Does.Contain("""
            "defaults": { "hero": { "fields": { "headline": "Theme headline" } } }
            """.Trim()));
    }

    // Each case removes levels from the top: site id, site name, theme id, theme name; the schema default is "Schema headline".
    [TestCase(true, true, true, true, "site id", TestName = "Ids_resolve_in_order(site id first)")]
    [TestCase(false, true, true, true, "site name", TestName = "Ids_resolve_in_order(then site name)")]
    [TestCase(false, false, true, true, "theme id", TestName = "Ids_resolve_in_order(then theme id)")]
    [TestCase(false, false, false, true, "theme name", TestName = "Ids_resolve_in_order(then theme name)")]
    [TestCase(false, false, false, false, "Schema headline", TestName = "Ids_resolve_in_order(then the schema default)")]
    public void Ids_resolve_in_order(bool siteId, bool siteName, bool themeId, bool themeName, string expected)
    {
        var site = new List<string>();
        if (siteId) site.Add(""" "home-top": { "fields": { "headline": "site id" }, "variant": "split" } """);
        if (siteName) site.Add(""" "hero": { "fields": { "headline": "site name" }, "variant": "full-bleed" } """);
        var theme = new List<string>();
        if (themeId) theme.Add(""" "home-top": { "fields": { "headline": "theme id" } } """);
        if (themeName) theme.Add(""" "hero": { "fields": { "headline": "theme name" } } """);

        var resolution = ResolveWithIds($$"""{ "sections": { {{string.Join(",", site)}} } }""", string.Join(",", theme));

        Assert.That(Problems(resolution), Is.Empty);
        Assert.That(Headline(resolution, "home-top"), Is.EqualTo(expected));
    }

    [Test]
    public void Variant_resolves_in_the_same_order()
    {
        var themeOnly = ResolveWithIds("{}", """ "hero": { "variant": "split" }, "home-top": { "variant": "full-bleed" } """);
        var siteName = ResolveWithIds("""{ "sections": { "hero": { "variant": "split" } } }""", """ "home-top": { "variant": "full-bleed" } """);
        var siteId = ResolveWithIds("""{ "sections": { "hero": { "variant": "full-bleed" }, "home-top": { "variant": "split" } } }""");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ResolveWithIds("{}", "").Site.Sections["home-top"].Variant, Is.EqualTo("split"), "first variant");
            Assert.That(themeOnly.Site.Sections["home-top"].Variant, Is.EqualTo("full-bleed"), "theme id beats theme name");
            Assert.That(themeOnly.Site.Sections["hero"].Variant, Is.EqualTo("split"), "the component itself ignores id defaults");
            Assert.That(siteName.Site.Sections["home-top"].Variant, Is.EqualTo("split"), "site name beats theme id");
            Assert.That(siteId.Site.Sections["home-top"].Variant, Is.EqualTo("split"), "site id beats site name");
            Assert.That(siteId.Site.Sections["hero"].Variant, Is.EqualTo("full-bleed"));
        }
    }

    [Test]
    public void Levels_merge_one_field_at_a_time()
    {
        var resolution = ResolveWithIds("""{ "sections": { "home-top": { "fields": { "headline": "site id" } }, "hero": { "fields": { "cta": "site name" } } } }""");

        Assert.That(Headline(resolution, "home-top"), Is.EqualTo("site id"));
        Assert.That(resolution.Site.Sections["home-top"].Fields["cta"]!.GetValue<string>(), Is.EqualTo("site name"));
        Assert.That(Headline(resolution, "hero"), Is.EqualTo("Theme headline"), "the id's values don't reach the component's own entry");
    }

    // site.unknown_field (warning): field names the schema doesn't declare. The value is passed on as before.

    [Test]
    public void Site_unknown_field_warns_and_keeps_the_value()
    {
        var resolution = Resolve("""{ "sections": { "hero": { "fields": { "headlin": "Spring sale", "cta": "Go" } } } }""");

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownField) }));
        var problem = resolution.Problems[0];
        Assert.That(problem.Severity, Is.EqualTo(ProblemSeverity.Warning));
        Assert.That(problem.Message, Does.StartWith("sections.hero.fields.headlin: component \"hero\" has no field \"headlin\" (its fields: headline, cta)."));
        Assert.That(Field(resolution, "headlin"), Is.EqualTo("Spring sale"), "still passed to the template, as before the warning");
        Assert.That(Field(resolution, "headline"), Is.EqualTo("Theme headline"), "the misspelled value doesn't replace the real field");
        Assert.That(Field(resolution, "cta"), Is.EqualTo("Go"));
    }

    [Test]
    public void Site_unknown_field_in_a_list_item_names_the_item()
    {
        var resolution = ResolveNav("""[ { "label": "A", "link": "/a" }, { "label": "B" }, { "lable": "C", "link": "/c", "colour": "red" } ]""");

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownField), ("site.json", ProblemCodes.SiteUnknownField) }));
        Assert.That(resolution.Problems.Select(p => p.Severity), Has.All.EqualTo(ProblemSeverity.Warning));
        Assert.That(Messages(resolution), Is.EqualTo(new[]
        {
            "sections.hero.fields.nav[2].lable: an item of \"nav\" in component \"hero\" has no field \"lable\" (item fields: label, link). Check the spelling; the value is not checked against any field.",
            "sections.hero.fields.nav[2].colour: an item of \"nav\" in component \"hero\" has no field \"colour\" (item fields: label, link). Check the spelling; the value is not checked against any field.",
        }));
        Assert.That(Nav(resolution), Is.EqualTo("""[{"label":"A","link":"/a"},{"label":"B"},{"lable":"C","link":"/c","colour":"red"}]"""), "the list is kept as given");
    }

    [Test]
    public void Site_unknown_field_under_a_section_id_names_the_id_and_its_component()
    {
        var resolution = ResolveWithIds("""{ "sections": { "home-top": { "fields": { "headline": "A", "subtitle": "B" } } } }""");

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownField) }));
        Assert.That(Messages(resolution)[0], Does.StartWith("sections.home-top.fields.subtitle: component \"hero\" has no field \"subtitle\""));
        Assert.That(Headline(resolution, "home-top"), Is.EqualTo("A"));
        Assert.That(resolution.Site.Sections["home-top"].Fields["subtitle"]!.GetValue<string>(), Is.EqualTo("B"));
    }

    [Test]
    public void Site_unknown_field_is_not_raised_for_lists_that_are_reported_otherwise()
    {
        // Not an array of objects: site.invalid_list only. Declared names inside items: nothing.
        Assert.That(Problems(ResolveNav("\"Inventory\"")), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteInvalidList) }));
        Assert.That(Problems(ResolveNav("""[ { "label": "A", "link": "/a" } ]""")), Is.Empty);
    }

    [Test]
    public void Site_unknown_field_is_reported_once_however_many_placements_use_the_entry()
    {
        // The hero entry is used by "hero" and by the id "home-top"; its values are checked once.
        var resolution = ResolveWithIds("""{ "sections": { "hero": { "fields": { "headlin": "x" } } } }""");

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownField) }));
    }

    [Test]
    public void Each_id_is_resolved_on_its_own()
    {
        var ids = new Dictionary<string, string> { ["home-top"] = "hero", ["home-bottom"] = "hero" };
        var resolution = ResolveWithIds("""{ "sections": { "home-top": { "fields": { "headline": "top" } } } }""", ids: ids);

        Assert.That(Headline(resolution, "home-top"), Is.EqualTo("top"));
        Assert.That(Headline(resolution, "home-bottom"), Is.EqualTo("Theme headline"));
        Assert.That(resolution.Site.Sections["home-top"].Fields["headline"], Is.Not.SameAs(resolution.Site.Sections["hero"].Fields["headline"]));
    }

    [Test]
    public void Site_unknown_section_accepts_ids()
    {
        var resolution = ResolveWithIds("""{ "sections": { "home-top": { }, "home-bottom": { } } }""");

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownSection) }));
        Assert.That(Messages(resolution)[0], Does.StartWith("sections.home-bottom: ").And.Contain("component or section id"));
    }

    [Test]
    public void Without_section_ids_an_id_is_an_unknown_section()
    {
        var resolution = ResolveWithIds("""{ "sections": { "home-top": { } } }""", ids: new Dictionary<string, string>());
        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownSection) }));
    }

    [Test]
    public void An_id_for_a_component_that_does_not_exist_is_ignored()
    {
        // A host may pass ids from an older compile; the renderer then has no such component anyway.
        var resolution = ResolveWithIds("""{ "sections": { "old": { } } }""", ids: new Dictionary<string, string> { ["old"] = "gone" });

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownSection) }));
        Assert.That(resolution.Site.Sections.ContainsKey("old"), Is.False);
    }

    [Test]
    public void A_bad_site_id_value_falls_back_to_the_site_name_value()
    {
        using var harness = new RenderHarness().With("components/hero/hero.schema.json", HeroWithLink);
        var theme = ThemeLoader.Load(harness.Theme.Root).Theme!;
        var site = SiteLoader.Parse("""
            { "sections": {
                "home-top": { "variant": "nope", "fields": { "cta_link": "javascript:alert(1)" } },
                "hero": { "fields": { "cta_link": "/from-site-name" } } } }
            """).Site!;

        var resolution = SiteResolver.Resolve(theme, site, sectionIds: HomeTop);

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteUnknownVariant), ("site.json", ProblemCodes.SiteInvalidLink) }));
        Assert.That(Messages(resolution), Has.All.StartWith("sections.home-top."));
        Assert.That(resolution.Site.Sections["home-top"].Fields["cta_link"]!.GetValue<string>(), Is.EqualTo("/from-site-name"));
        Assert.That(resolution.Site.Sections["home-top"].Variant, Is.EqualTo("split"));
    }

    [Test]
    public void A_problem_in_a_shared_entry_is_reported_once()
    {
        using var harness = new RenderHarness().With("components/hero/hero.schema.json", HeroWithLink);
        var theme = ThemeLoader.Load(harness.Theme.Root).Theme!;
        var site = SiteLoader.Parse("""{ "sections": { "hero": { "fields": { "cta_link": "javascript:alert(1)" } } } }""").Site!;
        var ids = new Dictionary<string, string> { ["a"] = "hero", ["b"] = "hero" };

        var resolution = SiteResolver.Resolve(theme, site, sectionIds: ids);

        Assert.That(Problems(resolution), Is.EqualTo(new[] { ("site.json", ProblemCodes.SiteInvalidLink) }));
        Assert.That(resolution.Site.Sections["a"].Fields["cta_link"]!.GetValue<string>(), Is.EqualTo("/inventory"));
    }

    [Test]
    public void An_invalid_theme_id_variant_is_skipped()
    {
        // Reported when the theme is compiled (defaults.unknown_variant); resolution just moves on.
        var resolution = ResolveWithIds("{}", """ "hero": { "variant": "full-bleed" }, "home-top": { "variant": "nope" } """);
        Assert.That(resolution.Site.Sections["home-top"].Variant, Is.EqualTo("full-bleed"));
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
