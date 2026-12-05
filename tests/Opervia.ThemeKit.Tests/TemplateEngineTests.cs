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

    private static PlacedOutput[] Placed(string text) => Engine.Analyze(Compile(text)).PlacedOutputs.ToArray();

    [TestCase("<a href=\"{{ u }}\">", "href", TestName = "Analyze_finds_outputs_at_the_start_of_a_url(href)")]
    [TestCase("<img src=\"{{ u }}\">", "src", TestName = "Analyze_finds_outputs_at_the_start_of_a_url(src)")]
    [TestCase("<a HREF='{{ u }}'>", "href", TestName = "Analyze_finds_outputs_at_the_start_of_a_url(uppercase, single quotes)")]
    [TestCase("<a href={{ u }}>", "href", TestName = "Analyze_finds_outputs_at_the_start_of_a_url(unquoted)")]
    [TestCase("<a class=\"x\"\n   href = \"{{ u }}\">", "href", TestName = "Analyze_finds_outputs_at_the_start_of_a_url(spaces and newline)")]
    [TestCase("<a href=\"{% if a %}{{ u }}{% endif %}\">", "href", TestName = "Analyze_finds_outputs_at_the_start_of_a_url(inside a tag block)")]
    public void Analyze_finds_outputs_at_the_start_of_a_url(string template, string attribute)
    {
        var placed = Placed(template).Single();
        Assert.That((placed.Placement, placed.Attribute, placed.Variable), Is.EqualTo((OutputPlacement.UrlAttributeStart, attribute, "u")));
    }

    [TestCase("<a href=\"/vehicle/{{ u }}\">", TestName = "Analyze_ignores_outputs_that_cannot_choose_the_scheme(after a path)")]
    [TestCase("<a data-href=\"{{ u }}\">", TestName = "Analyze_ignores_outputs_that_cannot_choose_the_scheme(other attribute)")]
    [TestCase("<a title=\"{{ u }}\">", TestName = "Analyze_ignores_outputs_that_cannot_choose_the_scheme(title)")]
    [TestCase("<p>href=\"{{ u }}\"</p>", TestName = "Analyze_ignores_outputs_that_cannot_choose_the_scheme(text, not a tag)")]
    [TestCase("<p>{{ u }}</p>", TestName = "Analyze_ignores_outputs_that_cannot_choose_the_scheme(element text)")]
    public void Analyze_ignores_outputs_that_cannot_choose_the_scheme(string template)
    {
        Assert.That(Placed(template), Is.Empty);
    }

    [Test]
    public void Analyze_counts_only_the_first_output_of_a_url_value()
    {
        var placed = Placed("<a href=\"{{ a }}{{ b }}\">");
        Assert.That(placed.Select(p => p.Variable), Is.EqualTo(new[] { "a" }));
    }

    [Test]
    public void Analyze_records_filters_first_to_last_and_the_line()
    {
        var placed = Engine.Analyze(Compile("<p>\n<a href=\"{{ fields.link | strip | safe_url }}\">", firstLine: 10)).PlacedOutputs.Single();

        Assert.That(placed.Filters, Is.EqualTo(new[] { "strip", "safe_url" }));
        Assert.That((placed.Variable, placed.Line), Is.EqualTo(("fields.link", 11)));
    }

    [TestCase("<p style=\"color: {{ c }}\">", OutputPlacement.StyleAttribute, TestName = "Analyze_finds_data_in_styles(attribute)")]
    [TestCase("<p STYLE='background: url({{ c }})'>", OutputPlacement.StyleAttribute, TestName = "Analyze_finds_data_in_styles(attribute, single quotes)")]
    [TestCase("<style>\n  .a { color: {{ c }}; }\n</style>", OutputPlacement.StyleElement, TestName = "Analyze_finds_data_in_styles(element)")]
    [TestCase("<style media=\"print\">.a{content:\"{{ c }}\"}</style>", OutputPlacement.StyleElement, TestName = "Analyze_finds_data_in_styles(element with attributes)")]
    public void Analyze_finds_data_in_styles(string template, OutputPlacement placement)
    {
        Assert.That(Placed(template).Single().Placement, Is.EqualTo(placement));
    }

    [TestCase("<style>.a{}</style><p>{{ c }}</p>", TestName = "Analyze_ignores_outputs_outside_styles(after the style element)")]
    [TestCase("<p style=\"color: red\" title=\"{{ c }}\">", TestName = "Analyze_ignores_outputs_outside_styles(after the style attribute)")]
    [TestCase("<stylesheet-note>{{ c }}</stylesheet-note>", TestName = "Analyze_ignores_outputs_outside_styles(element whose name starts with style)")]
    public void Analyze_ignores_outputs_outside_styles(string template)
    {
        Assert.That(Placed(template), Is.Empty);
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

    // Errors the template language raises while rendering are problems, never exceptions (AGENTS.md §7).

    [TestCase("{% if v.price > 0 %}y{% endif %}", "comparison of String with Integer failed", TestName = "Liquid_errors_are_render_errors(string compared with number)")]
    [TestCase("{{ v.count | divided_by: 0 }}", "divided by 0", TestName = "Liquid_errors_are_render_errors(division by zero)")]
    [TestCase("{{ v.count | modulo: 0 }}", "divided by 0", TestName = "Liquid_errors_are_render_errors(modulo zero)")]
    public async Task Liquid_errors_are_render_errors(string template, string message)
    {
        var model = new JsonObject { ["v"] = new JsonObject { ["price"] = "15990", ["count"] = 3 } };

        var result = await new EngineHarness().RenderAsync(template, model);

        Assert.That(result.Html, Is.Null);
        Assert.That(result.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("layouts/t.liquid", ProblemCodes.RenderError) }));
        Assert.That(result.Problems[0].Message, Does.Contain(message));
    }

    [Test]
    public async Task A_liquid_error_inside_a_section_or_snippet_is_reported_at_the_rendered_template()
    {
        var model = new JsonObject { ["v"] = new JsonObject { ["price"] = "15990" } };
        var engine = new EngineHarness()
            .WithSection("hero", "{% if 1 > 'a' %}{% endif %}")
            .WithPartial("card", "{% if v.price > 0 %}{% endif %}");

        foreach (var template in new[] { "{% section 'hero' %}", "{% render 'card', v: v %}" })
        {
            var result = await engine.RenderAsync(template, model);
            Assert.That(result.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("layouts/t.liquid", ProblemCodes.RenderError) }), template);
        }
    }

    [Test]
    public async Task Any_other_exception_during_a_render_is_a_render_error()
    {
        var engine = new EngineHarness();
        var template = engine.Compile("a{% section 'hero' %}b");
        var request = new TemplateRenderRequest(template, new JsonObject(), engine.Partials, _ => throw new InvalidCastException("boom"), "");

        var result = await engine.Engine.RenderAsync(request);

        Assert.That(result.Html, Is.Null);
        Assert.That(result.Problems.Select(p => (p.Path, p.Code, p.Message)), Is.EqualTo(new[] { ("layouts/t.liquid", ProblemCodes.RenderError, "boom") }));
    }

    [Test]
    public void Cancelling_a_render_that_fails_otherwise_still_throws_cancellation()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var model = new JsonObject { ["v"] = new JsonObject { ["price"] = "15990" } };

        Assert.That(() => new EngineHarness().RenderAsync("{% if v.price > 0 %}{% endif %}", model, cancelled.Token), Throws.InstanceOf<OperationCanceledException>());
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
