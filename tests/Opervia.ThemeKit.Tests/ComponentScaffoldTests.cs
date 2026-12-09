using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary><see cref="ComponentScaffold"/>: the files <c>scaffold_component</c> writes.</summary>
public class ComponentScaffoldTests
{
    [TestCase("hero")]
    [TestCase("promo-banner")]
    [TestCase("card2")]
    [TestCase("a-1-b")]
    public void Plain_names_are_valid(string name)
    {
        Assert.That(ComponentScaffold.IsValidName(name), Is.True);
    }

    [TestCase("")]
    [TestCase("Hero")]
    [TestCase("2cards")]
    [TestCase("-hero")]
    [TestCase("hero-")]
    [TestCase("promo--banner")]
    [TestCase("promo_banner")]
    [TestCase("../hero")]
    [TestCase("a/b")]
    [TestCase("a\\b")]
    [TestCase("hero.liquid")]
    [TestCase("C:hero")]
    [TestCase("héro")]
    public void Anything_else_is_not(string name)
    {
        Assert.That(ComponentScaffold.IsValidName(name), Is.False);
        Assert.Throws<ArgumentException>(() => ComponentScaffold.Files(name));
    }

    [Test]
    public void Names_have_a_length_limit()
    {
        Assert.That(ComponentScaffold.IsValidName(new string('a', ComponentScaffold.MaxNameLength)), Is.True);
        Assert.That(ComponentScaffold.IsValidName(new string('a', ComponentScaffold.MaxNameLength + 1)), Is.False);
    }

    [Test]
    public void Files_are_the_template_and_schema_in_the_component_folder()
    {
        var files = ComponentScaffold.Files("promo-banner");

        Assert.That(files.Select(f => f.Path), Is.EqualTo(new[] { "components/promo-banner/promo-banner.liquid", "components/promo-banner/promo-banner.schema.json" }));
        var schema = JsonNode.Parse(files[1].Content)!;
        Assert.That(schema["name"]!.GetValue<string>(), Is.EqualTo("promo-banner"));
        Assert.That(schema["variants"]!.AsArray().Select(v => v!.GetValue<string>()), Is.EqualTo(new[] { "default" }));
        Assert.That(schema["fields"]!["headline"]!["default"]!.GetValue<string>(), Is.EqualTo("Promo banner"));
        Assert.That(files[0].Content, Does.Contain("{{ fields.link | safe_url }}"));
    }

    [Test]
    public void Variants_are_used_in_order()
    {
        var schema = JsonNode.Parse(ComponentScaffold.Files("promo", ["wide", "narrow"])[1].Content)!;
        Assert.That(schema["variants"]!.AsArray().Select(v => v!.GetValue<string>()), Is.EqualTo(new[] { "wide", "narrow" }));
    }

    [TestCase(new string[] { "Wide" }, "uppercase")]
    [TestCase(new string[] { "wide", "wide" }, "repeated")]
    [TestCase(new string[] { "a b" }, "space")]
    public void Bad_variants_are_refused(string[] variants, string reason)
    {
        _ = reason; // Names the case; a lone array argument would be expanded by NUnit.
        Assert.Throws<ArgumentException>(() => ComponentScaffold.Files("promo", variants));
    }

    [Test]
    public async Task A_scaffolded_component_validates_with_no_problems_and_renders()
    {
        using var theme = new TempTheme()
            .WithManifest()
            .With("layouts/home.liquid", """{% section "promo-banner" %}""");
        foreach (var file in ComponentScaffold.Files("promo-banner", ["wide", "narrow"]))
        {
            theme.With(file.Path, file.Content);
        }

        var check = ThemeCheck.Run(theme.Root, TestEngine.Instance);
        Assert.That(check.Problems, Is.Empty, "no errors and no warnings");

        var site = SiteResolver.Resolve(check.Theme!, SiteConfig.Empty).Site;
        var html = (await check.Renderer!.RenderAsync("home", site)).Html;
        Assert.That(html, Does.Contain("<section class=\"promo-banner promo-banner--wide\">").And.Contain("<h2>Promo banner</h2>").And.Contain("href=\"/\""));
    }
}
