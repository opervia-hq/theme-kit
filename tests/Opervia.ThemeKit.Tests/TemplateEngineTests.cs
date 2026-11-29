using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// The <see cref="ITemplateEngine"/> contract: compile, analyze and render, through the interface only.
/// Sandbox rules are in <see cref="SandboxTests"/>.
/// </summary>
public class TemplateEngineTests
{
    private static ITemplateEngine Engine => TemplateEngine.Default;

    private static ICompiledTemplate Compile(string text, int firstLine = 1) =>
        Engine.Compile(new TemplateSource("layouts/t.liquid", text, firstLine)).Template!;

    // Compile

    [Test]
    public void Compile_returns_a_template_that_keeps_its_path()
    {
        var result = Engine.Compile(new TemplateSource("snippets/card.liquid", "{{ x }}"));

        Assert.That(result.Problems, Is.Empty);
        Assert.That(result.Template!.Path, Is.EqualTo("snippets/card.liquid"));
    }

    [Test]
    public void Parse_error_line_is_offset_by_the_first_line()
    {
        var result = Engine.Compile(new TemplateSource("layouts/home.liquid", "<p>\n{% if %}", FirstLine: 4));

        Assert.That(result.Template, Is.Null);
        var problem = result.Problems.Single();
        Assert.That((problem.Path, problem.Code), Is.EqualTo(("layouts/home.liquid:5", ProblemCodes.TemplateParseError)));
        Assert.That(problem.Message, Does.EndWith("(column 6)"));
    }

    // Analyze

    [Test]
    public void Analyze_lists_sections_and_snippets_in_order_with_lines()
    {
        var analysis = Engine.Analyze(Compile("{% section 'hero' %}\n{% for r in records %}\n  {% render 'card', record: r %}{% section \"cta\" %}\n{% endfor %}", firstLine: 4));

        Assert.That(analysis.Sections, Is.EqualTo(new[] { new TemplateReference("hero", 4), new TemplateReference("cta", 6) }));
        Assert.That(analysis.Snippets, Is.EqualTo(new[] { new TemplateReference("card", 6) }));
    }

    [Test]
    public void Analyze_lists_variable_paths_read_under_fields_record_and_site_tokens()
    {
        var analysis = Engine.Analyze(Compile("""
            {{ fields.headline }}{{ fields['cta'].label }}{% if record.price > 0 %}{{ record.model | append: fields.suffix }}{% endif %}
            {{ site.tokens['color.primary'] }}{{ site.tokens.density }}{{ record[key] }}{{ record[key].vin }}{{ fields.headline }}
            {{ site.brand.tagline }}{{ records.size }}{{ other.value }}{% assign a = site.name %}
            """));

        Assert.That(analysis.Variables, Is.EqualTo(new[]
        {
            "fields.cta.label", "fields.headline", "fields.suffix", "record", "record.model", "record.price",
            "site.tokens.color.primary", "site.tokens.density",
        }));
    }

    [Test]
    public void Analyze_ignores_comments_and_raw_blocks()
    {
        var analysis = Engine.Analyze(Compile("{% comment %}{% section 'a' %}{% render 'b' %}{{ fields.c }}{% endcomment %}{% raw %}{% section 'd' %}{{ record.e }}{% endraw %}"));

        Assert.That(analysis.Sections, Is.Empty);
        Assert.That(analysis.Snippets, Is.Empty);
        Assert.That(analysis.Variables, Is.Empty);
    }

    [Test]
    public void Analyze_skips_sections_with_computed_names()
    {
        Assert.That(Engine.Analyze(Compile("{% section name %}")).Sections, Is.Empty);
    }

    // Render

    [Test]
    public async Task Render_writes_the_model_and_styles()
    {
        var engine = new EngineHarness { Styles = "<style>:root{}</style>" };
        Assert.That(await engine.RenderHtmlAsync("{% theme_styles %}{{ a }}", new JsonObject { ["a"] = 1 }), Is.EqualTo("<style>:root{}</style>1"));
    }

    [Test]
    public async Task Section_renders_its_template_with_variant_and_fields()
    {
        var engine = new EngineHarness().WithSection("hero", "{{ variant }}:{{ fields.h }}", variant: "split", fields: new JsonObject { ["h"] = "Hi" });
        Assert.That(await engine.RenderHtmlAsync("[{% section 'hero' %}]"), Is.EqualTo("[split:Hi]"));
    }

    [Test]
    public async Task Section_can_be_rendered_twice()
    {
        var engine = new EngineHarness().WithSection("hero", "{{ fields.h }}", fields: new JsonObject { ["h"] = "x" });
        Assert.That(await engine.RenderHtmlAsync("{% section 'hero' %}{% section 'hero' %}"), Is.EqualTo("xx"));
    }

    [Test]
    public async Task Unknown_section_at_render_is_a_render_error()
    {
        var result = await new EngineHarness().RenderAsync("{% section 'nope' %}");

        Assert.That(result.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("layouts/t.liquid", ProblemCodes.RenderError) }));
        Assert.That(result.Problems[0].Message, Does.Contain("no component \"nope\""));
    }

    [Test]
    public void A_template_from_another_engine_instance_is_accepted_but_a_foreign_one_is_not()
    {
        var template = TemplateEngine.Create().Compile(new TemplateSource("layouts/t.liquid", "{{ 1 }}")).Template!;
        var request = new TemplateRenderRequest(new ForeignTemplate(), new JsonObject(), new Dictionary<string, ICompiledTemplate>(), _ => null, "");

        Assert.That(async () => (await Engine.RenderAsync(request with { Template = template })).Html, Is.EqualTo("1"));
        Assert.That(() => Engine.RenderAsync(request), Throws.ArgumentException);
        Assert.That(() => Engine.Analyze(new ForeignTemplate()), Throws.ArgumentException);
    }

    private sealed class ForeignTemplate : ICompiledTemplate
    {
        public string Path => "layouts/foreign.liquid";
    }
}
