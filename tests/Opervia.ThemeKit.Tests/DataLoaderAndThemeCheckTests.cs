using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

public class DataLoaderTests
{
    [Test]
    public void Data_object_loads()
    {
        var result = DataLoader.Parse("""{ "inventory": [ { "slug": "a" } ] }""");

        Assert.That(result.Problems, Is.Empty);
        Assert.That(result.Data!["inventory"]![0]!["slug"]!.GetValue<string>(), Is.EqualTo("a"));
    }

    [TestCase("{\n  \"inventory\": [\n    1,\n  ]\n}", "data.json:4", TestName = "Data_invalid_json(trailing comma)")]
    [TestCase("{ \"a\": 1, \"a\": 2 }", "data.json", TestName = "Data_invalid_json(duplicate property, no line from the parser)")]
    [TestCase("{ /* note */ \"a\": 1 }", "data.json:1", TestName = "Data_invalid_json(comment)")]
    [TestCase("[ { \"slug\": \"a\" } ]", "data.json", TestName = "Data_invalid_json(not an object)")]
    [TestCase("null", "data.json", TestName = "Data_invalid_json(null)")]
    public void Data_invalid_json(string json, string path)
    {
        var result = DataLoader.Parse(json);

        Assert.That(result.Data, Is.Null);
        Assert.That(result.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { (path, ProblemCodes.DataInvalidJson) }));
    }
}

/// <summary>Load + validate + compile in one call (AGENTS.md §7).</summary>
public class ThemeCheckTests
{
    [Test]
    public void Valid_theme_gives_a_renderer()
    {
        using var harness = new RenderHarness();

        var check = ThemeCheck.Run(harness.Theme.Root, TestEngine.Instance);

        Assert.That(check.Problems, Is.Empty);
        Assert.That(check.Renderer, Is.Not.Null);
    }

    [Test]
    public void Problems_from_all_three_steps_are_reported_together_and_no_renderer_is_given()
    {
        using var harness = new RenderHarness()
            .With("components/banner/banner.liquid", "<b></b>")
            .With("components/banner/banner.schema.json", "{")
            .With("theme.json", RenderHarness.Manifest.Replace("\"#C8102E\"", "\"red\""))
            .With("snippets/card.liquid", "{% if %}");

        var check = ThemeCheck.Run(harness.Theme.Root, TestEngine.Instance);

        Assert.That(check.Problems.Select(p => p.Code), Is.EquivalentTo(new[] { ProblemCodes.ThemeInvalidJson, ProblemCodes.TokenInvalidDefault, ProblemCodes.TemplateParseError }));
        Assert.That(check.Renderer, Is.Null);
        Assert.That(check.Theme, Is.Not.Null);
    }

    [Test]
    public void Json_problems_alone_withhold_the_renderer_even_though_templates_compile()
    {
        using var harness = new RenderHarness().With("theme.json", RenderHarness.Manifest.Replace("\"#C8102E\"", "\"red\""));

        var check = ThemeCheck.Run(harness.Theme.Root, TestEngine.Instance);

        Assert.That(check.Problems.Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.TokenInvalidDefault }));
        Assert.That(check.Renderer, Is.Null);
    }

    [Test]
    public void Missing_manifest_stops_before_compiling()
    {
        using var theme = new TempTheme().With("layouts/home.liquid", "{% if %}");

        var check = ThemeCheck.Run(theme.Root, TestEngine.Instance);

        Assert.That(check.Problems.Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.ThemeMissingManifest }));
        Assert.That(check.Theme, Is.Null);
    }
}
