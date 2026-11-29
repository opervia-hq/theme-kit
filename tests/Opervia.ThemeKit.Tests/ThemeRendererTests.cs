using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>The theme-level renderer: compile checks, tags, filters and data modes (spec §5.4–5.6).</summary>
public class ThemeRendererTests
{
    private static (string Path, string Code)[] Codes(IEnumerable<Problem> problems) =>
        problems.Select(p => (p.Path, p.Code)).ToArray();

    // Compile: template.* and layout.unknown_section

    [Test]
    public void Template_parse_error_in_a_layout_reports_the_line_in_the_file()
    {
        using var harness = new RenderHarness().With("layouts/home.liquid", "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n<h1>ok</h1>\n{% if %}\n");

        var result = ThemeRenderer.Compile(harness.Load());

        Assert.That(result.Renderer, Is.Null);
        var problem = result.Problems.Single();
        Assert.That((problem.Path, problem.Code), Is.EqualTo(("layouts/home.liquid:5", ProblemCodes.TemplateParseError)));
        Assert.That(problem.Message, Does.Not.Contain(" at ("));
    }

    [TestCase("components/hero/hero.liquid", "<h1>\n{% for x in y %}\nnever closed", "components/hero/hero.liquid:3", TestName = "Template_parse_error(component)")]
    [TestCase("snippets/card.liquid", "{{ record.model | }}", "snippets/card.liquid:1", TestName = "Template_parse_error(snippet)")]
    public void Template_parse_error(string file, string source, string expectedPath)
    {
        using var harness = new RenderHarness().With(file, source);
        Assert.That(Codes(harness.CompileProblems()), Is.EqualTo(new[] { (expectedPath, ProblemCodes.TemplateParseError) }));
    }

    [Test]
    public void Template_too_large()
    {
        using var harness = new RenderHarness().With("snippets/big.liquid", new string('x', 200 * 1024 + 1));
        Assert.That(Codes(harness.CompileProblems()), Is.EqualTo(new[] { ("snippets/big.liquid", ProblemCodes.TemplateTooLarge) }));
    }

    [Test]
    public void Template_at_the_size_limit_compiles()
    {
        using var harness = new RenderHarness().With("snippets/big.liquid", new string('x', 200 * 1024));
        Assert.That(harness.CompileProblems(), Is.Empty);
    }

    [Test]
    public void Layout_unknown_section_reports_the_line_in_any_template()
    {
        using var harness = new RenderHarness()
            .With("layouts/home.liquid", "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n{% section \"hero\" %}\n<main>\n  {%- section 'footer' -%}\n</main>\n")
            .With("snippets/card.liquid", "<p>\n{% section 'sidebar' %}</p>");

        Assert.That(Codes(harness.CompileProblems()), Is.EquivalentTo(new[]
        {
            ("layouts/home.liquid:6", ProblemCodes.LayoutUnknownSection),
            ("snippets/card.liquid:2", ProblemCodes.LayoutUnknownSection),
        }));
    }

    [Test]
    public void Section_tags_in_comments_and_raw_blocks_are_not_checked()
    {
        using var harness = new RenderHarness().WithLayout("{% comment %}{% section 'old' %}{% endcomment %}{% raw %}{% section 'doc' %}{% endraw %}");
        Assert.That(harness.CompileProblems(), Is.Empty);
    }

    // Rendering

    [Test]
    public async Task Home_renders_styles_section_and_snippets_with_page_size()
    {
        using var harness = new RenderHarness();

        Assert.That(await harness.RenderHtmlAsync("home"), Is.EqualTo(
            "<style>:root{--color-primary:#C8102E;--density:comfortable;}</style>"
            + "<h1 class=\"split\">Theme headline</h1><a>Browse</a>"
            + "<p>Alpha|$32,990</p><p>Beta|$19.50</p>"));
    }

    [Test]
    public async Task Site_values_reach_the_output()
    {
        using var harness = new RenderHarness();

        var html = await harness.RenderHtmlAsync("home", """
            { "tokens": { "color.primary": "#0055AA" },
              "sections": { "hero": { "variant": "full-bleed", "fields": { "headline": "Spring sale" } } } }
            """);

        Assert.That(html, Does.StartWith("<style>:root{--color-primary:#0055AA;--density:comfortable;}</style><h1 class=\"full-bleed\">Spring sale</h1>"));
    }

    [Test]
    public async Task Theme_styles_links_theme_css_when_present()
    {
        using var harness = new RenderHarness().With("assets/theme.css", "body{}").WithLayout("{% theme_styles %}");

        Assert.That(await harness.RenderHtmlAsync(), Is.EqualTo("<style>:root{--color-primary:#C8102E;--density:comfortable;}</style>\n<link rel=\"stylesheet\" href=\"/assets/theme.css\">"));
    }

    [Test]
    public async Task Section_sees_the_model_plus_fields_and_variant_but_not_layout_variables()
    {
        using var harness = new RenderHarness()
            .With("components/hero/hero.liquid", "[{{ variant }}|{{ fields.cta }}|{{ site.tokens.density }}|{{ records.size }}|{{ outer }}]")
            .With("layouts/t.liquid", "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n{% assign outer = 'o' %}{% section 'hero' %}after:{{ variant }}{{ fields.cta }}");

        Assert.That(await harness.RenderHtmlAsync(), Is.EqualTo("[split|Browse|comfortable|3|]after:"));
    }

    [Test]
    public async Task Record_layout_renders_the_matching_record()
    {
        using var harness = new RenderHarness();
        Assert.That(await harness.RenderHtmlAsync("vehicle", recordKey: "c"), Is.EqualTo("<h2>Gamma $1,000</h2>"));
    }

    [Test]
    public void Record_layout_with_unknown_key_is_not_found()
    {
        using var harness = new RenderHarness();
        Assert.That(() => harness.RenderAsync("vehicle", recordKey: "zzz"), Throws.TypeOf<RenderNotFoundException>());
    }

    [Test]
    public void Unknown_layout_is_not_found()
    {
        using var harness = new RenderHarness();
        Assert.That(() => harness.RenderAsync("missing"), Throws.TypeOf<RenderNotFoundException>());
    }

    [Test]
    public async Task Record_layout_without_a_key_is_a_render_error()
    {
        using var harness = new RenderHarness();

        var result = await harness.RenderAsync("vehicle");

        Assert.That(Codes(result.Problems), Is.EqualTo(new[] { ("layouts/vehicle.liquid", ProblemCodes.RenderError) }));
        Assert.That(result.Problems[0].Message, Does.Contain("record key"));
    }

    [Test]
    public async Task Data_without_the_layouts_source_is_a_render_error()
    {
        using var harness = new RenderHarness();

        var result = await harness.RenderAsync("home", data: new JsonObject());

        Assert.That(Codes(result.Problems), Is.EqualTo(new[] { ("layouts/home.liquid", ProblemCodes.RenderError) }));
        Assert.That(result.Problems[0].Message, Does.Contain("\"inventory\" list"));
    }

    [TestCase("{{ 32990 | money }}", "$32,990")]
    [TestCase("{{ 19.5 | money }}", "$19.50")]
    [TestCase("{{ -5 | money }}", "-$5")]
    [TestCase("{{ '1234' | money }}", "$1,234")]
    [TestCase("{{ 'n/a' | money }}", "n/a")]
    [TestCase("{{ 12345 | number }}", "12,345")]
    [TestCase("{{ 1234.5 | number }}", "1,234.5")]
    [TestCase("{{ 'logo.png' | asset_url }}", "/assets/logo.png")]
    [TestCase("{{ 'img/my logo.png' | asset_url }}", "/assets/img/my%20logo.png")]
    public async Task Filters(string template, string expected)
    {
        using var harness = new RenderHarness().WithLayout(template);
        Assert.That(await harness.RenderHtmlAsync(), Is.EqualTo(expected));
    }

    [Test]
    public async Task Two_themes_with_the_same_snippet_name_render_their_own_snippet()
    {
        using var first = new RenderHarness().With("snippets/card.liquid", "first").WithLayout("{% render 'card' %}");
        using var second = new RenderHarness().With("snippets/card.liquid", "second").WithLayout("{% render 'card' %}");

        Assert.That(await first.RenderHtmlAsync(), Is.EqualTo("first"));
        Assert.That(await second.RenderHtmlAsync(), Is.EqualTo("second"));
    }

    [Test]
    public async Task Basic_fixture_renders_home()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "basic-theme");
        var theme = ThemeLoader.Load(path).Theme!;
        var renderer = ThemeRenderer.Compile(theme).Renderer!;
        var site = SiteResolver.Resolve(theme, SiteConfig.Empty).Site;
        var data = JsonNode.Parse("""{ "inventory": [ { "slug": "s", "year": 2024, "make": "Example", "model": "SUV", "price": 32990 } ] }""")!.AsObject();

        var html = (await renderer.RenderAsync("home", site, data)).Html;

        Assert.That(html, Does.Contain("--color-primary:#C8102E;"));
        Assert.That(html, Does.Contain("<h1>Find your next car</h1>"));
        Assert.That(html, Does.Contain("<h2>2024 Example SUV</h2>"));
        Assert.That(html, Does.Contain("<p>$32,990</p>"));
    }
}
