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
    private static ITemplateEngine Engine => TestEngine.Instance;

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

        Assert.That(analysis.Sections.Select(s => (s.Name, s.Line)), Is.EqualTo(new[] { ("hero", (int?)4), ("cta", 6) }));
        Assert.That(analysis.Snippets.Select(s => (s.Name, s.Line)), Is.EqualTo(new[] { ("card", (int?)6) }));
    }

    private static string[] SectionsOf(string text) => Engine.Analyze(Compile(text)).Sections
        .Select(s => $"{s.Name ?? "(computed)"}|{s.Id ?? "-"}|{string.Join(",", s.Arguments)}").ToArray();

    [TestCase("{% section 'hero' %}", "hero|-|", TestName = "Analyze_reads_section_arguments(none)")]
    [TestCase("{% section 'hero', id: 'home-latest' %}", "hero|home-latest|id", TestName = "Analyze_reads_section_arguments(id)")]
    [TestCase("{% section \"hero\", vehicle: v, count: 3 %}", "hero|-|vehicle,count", TestName = "Analyze_reads_section_arguments(data)")]
    [TestCase("{% section 'hero', vehicle: v, id: \"a-1\" %}", "hero|a-1|vehicle,id", TestName = "Analyze_reads_section_arguments(data and id)")]
    [TestCase("{% section 'hero',id:'x',fields:f %}", "hero|x|id,fields", TestName = "Analyze_reads_section_arguments(no spaces)")]
    [TestCase("{% section 'hero', id: page_id %}", "hero|-|id", TestName = "Analyze_reads_section_arguments(computed id)")]
    [TestCase("{% section name, id: 'x' %}", "(computed)|x|id", TestName = "Analyze_reads_section_arguments(computed name)")]
    [TestCase("{% section 'hero', id: 'a', id: 'b' %}", "hero|b|id,id", TestName = "Analyze_reads_section_arguments(last id wins)")]
    public void Analyze_reads_section_arguments(string text, string expected)
    {
        Assert.That(SectionsOf(text), Is.EqualTo(new[] { expected }));
    }

    [Test]
    public void Analyze_lists_variables_read_by_section_arguments()
    {
        var analysis = Engine.Analyze(Compile("{% section 'hero', vehicle: record.model, price: fields.price %}"));
        Assert.That(analysis.Variables, Is.EqualTo(new[] { "fields.price", "record.model" }));
    }

    [TestCase("{% include 'card' %}", 1, 11, TestName = "Include_is_a_parse_error_pointing_to_render(plain)")]
    [TestCase("<p>\n  {%- include \"card\", record: record -%}", 2, 14, TestName = "Include_is_a_parse_error_pointing_to_render(arguments, trimmed)")]
    [TestCase("{% if x %}{% include 'card' with x %}{% endif %}", 1, 21, TestName = "Include_is_a_parse_error_pointing_to_render(inside a block)")]
    public void Include_is_a_parse_error_pointing_to_render(string text, int line, int column)
    {
        var problem = Engine.Compile(new TemplateSource("layouts/t.liquid", text)).Problems.Single();

        Assert.That((problem.Path, problem.Code), Is.EqualTo(($"layouts/t.liquid:{line}", ProblemCodes.TemplateParseError)));
        Assert.That(problem.Message, Does.StartWith("{% include %} isn't supported: use {% render \"name\" %}").And.EndWith($"(column {column})"));
    }

    [Test]
    public void The_word_include_is_still_fine_elsewhere()
    {
        var result = Engine.Compile(new TemplateSource("layouts/t.liquid", "{% assign include = 'x' %}{{ include }} {% comment %}{% include 'a' %}{% endcomment %}{% raw %}{% include 'b' %}{% endraw %}"));
        Assert.That(result.Problems, Is.Empty);
    }
    [TestCase("{% section 'hero' junk %}", TestName = "Section_tag_syntax_errors(word after the name)")]
    [TestCase("{% section 'hero', %}", TestName = "Section_tag_syntax_errors(trailing comma)")]
    [TestCase("{% section 'hero', id %}", TestName = "Section_tag_syntax_errors(argument without a value)")]
    [TestCase("{% section 'hero', id: %}", TestName = "Section_tag_syntax_errors(empty value)")]
    [TestCase("{% section 'hero' id: 'x' %}", TestName = "Section_tag_syntax_errors(missing comma)")]
    [TestCase("{% section 'hero', vehicle: v | upcase %}", TestName = "Section_tag_syntax_errors(filter on an argument)")]
    [TestCase("{% section %}", TestName = "Section_tag_syntax_errors(no name)")]
    public void Section_tag_syntax_errors(string text)
    {
        var result = Engine.Compile(new TemplateSource("layouts/t.liquid", text));
        Assert.That(result.Problems.Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.TemplateParseError }));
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
    [TestCase("<a class=\"x\"\n   href = \"{{ u }}\">", "href", TestName = "Analyze_finds_outputs_at_the_start_of_a_url(spaces and newline)")]
    [TestCase("<a href=\"{% if a %}{{ u }}{% endif %}\">", "href", TestName = "Analyze_finds_outputs_at_the_start_of_a_url(inside a tag block)")]
    public void Analyze_finds_outputs_at_the_start_of_a_url(string template, string attribute)
    {
        var placed = Placed(template).Single();
        Assert.That((placed.Placement, placed.Attribute, placed.Variable), Is.EqualTo((OutputPlacement.UrlAttributeStart, attribute, "u")));
    }

    [TestCase("<a href={{ u }}>", "href", TestName = "Analyze_finds_outputs_in_unquoted_values(href)")]
    [TestCase("<p class=x{{ u }}>", "class", TestName = "Analyze_finds_outputs_in_unquoted_values(after part of the value)")]
    [TestCase("<p title=\"a\" data-x = {{ u }}>", "data-x", TestName = "Analyze_finds_outputs_in_unquoted_values(after a quoted attribute)")]
    public void Analyze_finds_outputs_in_unquoted_values(string template, string attribute)
    {
        var placed = Placed(template).Single();
        Assert.That((placed.Placement, placed.Attribute, placed.Variable), Is.EqualTo((OutputPlacement.UnquotedAttribute, attribute, "u")));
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

    // AssignFilters: a plain variable that assign sets before the output on every path.

    private static IReadOnlyList<string>? AssignFiltersOf(string template) => Placed(template).Single().AssignFilters;

    [TestCase("{% assign u = x | safe_url %}<a href=\"{{ u }}\">", new[] { "safe_url" }, TestName = "Analyze_gives_the_assign_filters(one assign)")]
    [TestCase("{% assign u = x | strip | asset_url %}<a href=\"{{ u }}\">", new[] { "asset_url" }, TestName = "Analyze_gives_the_assign_filters(last filter only)")]
    [TestCase("{% assign u = x | safe_url %}{% assign u = y | asset_url %}<a href=\"{{ u }}\">", new[] { "asset_url", "safe_url" }, TestName = "Analyze_gives_the_assign_filters(every assign)")]
    [TestCase("{% assign u = x | safe_url %}<a href=\"{{ u }}\">{% assign u = y %}", new[] { "", "safe_url" }, TestName = "Analyze_gives_the_assign_filters(a later assign without filters, e.g. in the next loop pass)")]
    [TestCase("{% for r in rs %}{% assign u = r.link | safe_url %}<a href=\"{{ u }}\">{% endfor %}", new[] { "safe_url" }, TestName = "Analyze_gives_the_assign_filters(assigned earlier in the same loop body)")]
    [TestCase("{% if c %}{% assign u = x | safe_url %}<a href=\"{{ u }}\">{% endif %}", new[] { "safe_url" }, TestName = "Analyze_gives_the_assign_filters(assigned earlier in the same branch)")]
    [TestCase("{% assign u = x | safe_url %}{% if c %}<a href=\"{{ u }}\">{% endif %}", new[] { "safe_url" }, TestName = "Analyze_gives_the_assign_filters(assigned before the branch)")]
    public void Analyze_gives_the_assign_filters(string template, string[] expected)
    {
        Assert.That(AssignFiltersOf(template), Is.EqualTo(expected));
    }

    [TestCase("<a href=\"{{ u }}\">", TestName = "Analyze_gives_no_assign_filters(never assigned)")]
    [TestCase("<a href=\"{{ u }}\">{% assign u = x | safe_url %}", TestName = "Analyze_gives_no_assign_filters(assigned only after the output)")]
    [TestCase("{% if c %}{% assign u = x | safe_url %}{% endif %}<a href=\"{{ u }}\">", TestName = "Analyze_gives_no_assign_filters(assigned only in a branch before)")]
    [TestCase("{% if c %}{% assign u = x | safe_url %}{% elsif d %}<a href=\"{{ u }}\">{% endif %}", TestName = "Analyze_gives_no_assign_filters(assigned in another branch, elsif)")]
    [TestCase("{% if c %}{% assign u = x | safe_url %}{% else %}<a href=\"{{ u }}\">{% endif %}", TestName = "Analyze_gives_no_assign_filters(assigned in another branch, else)")]
    [TestCase("{% if c %}{% elsif d %}{% assign u = x | safe_url %}{% else %}<a href=\"{{ u }}\">{% endif %}", TestName = "Analyze_gives_no_assign_filters(assigned in an elsif, output in else)")]
    [TestCase("{% unless c %}{% assign u = x | safe_url %}{% else %}<a href=\"{{ u }}\">{% endunless %}", TestName = "Analyze_gives_no_assign_filters(assigned in another branch, unless)")]
    [TestCase("{% case c %}{% when 1 %}{% assign u = x | safe_url %}{% when 2 %}<a href=\"{{ u }}\">{% endcase %}", TestName = "Analyze_gives_no_assign_filters(assigned in another when)")]
    [TestCase("{% for r in rs %}{% assign u = r | safe_url %}{% else %}<a href=\"{{ u }}\">{% endfor %}", TestName = "Analyze_gives_no_assign_filters(assigned in the loop body, output in its else)")]
    [TestCase("{% for r in rs %}{% assign u = r | safe_url %}{% endfor %}<a href=\"{{ u }}\">", TestName = "Analyze_gives_no_assign_filters(assigned in a loop that may not run)")]
    [TestCase("{% capture c %}{% assign u = x | safe_url %}{% endcapture %}<a href=\"{{ u }}\">", TestName = "Analyze_gives_no_assign_filters(assigned inside capture)")]
    [TestCase("{% assign u = x | safe_url %}{% capture u %}javascript:{% endcapture %}<a href=\"{{ u }}\">", TestName = "Analyze_gives_no_assign_filters(also captured)")]
    [TestCase("{% assign u = x | safe_url %}{% for u in rs %}<a href=\"{{ u }}\">{% endfor %}", TestName = "Analyze_gives_no_assign_filters(also a loop variable)")]
    [TestCase("{% assign u = x | safe_url %}{% tablerow u in rs %}{% endtablerow %}<a href=\"{{ u }}\">", TestName = "Analyze_gives_no_assign_filters(also a tablerow variable)")]
    [TestCase("{% assign u = x | safe_url %}{% increment u %}<a href=\"{{ u }}\">", TestName = "Analyze_gives_no_assign_filters(also a counter, increment)")]
    [TestCase("{% assign u = x | safe_url %}{% decrement u %}<a href=\"{{ u }}\">", TestName = "Analyze_gives_no_assign_filters(also a counter, decrement)")]
    [TestCase("{% ifchanged %}{% assign u = x | safe_url %}{% endifchanged %}<a href=\"{{ u }}\">", TestName = "Analyze_gives_no_assign_filters(assigned inside another block)")]
    [TestCase("{% assign u = x | safe_url %}<a href=\"{{ u.path }}\">", TestName = "Analyze_gives_no_assign_filters(a property of the variable)")]
    [TestCase("{% assign u = x | safe_url %}<a href=\"{{ u | strip }}\">", TestName = "Analyze_gives_no_assign_filters(the output has its own filters)")]
    public void Analyze_gives_no_assign_filters(string template)
    {
        Assert.That(AssignFiltersOf(template), Is.Null);
    }

    [TestCase("<p style=\"color: {{ c }}\">", nameof(OutputPlacement.StyleAttribute), TestName = "Analyze_finds_data_in_styles(attribute)")]
    [TestCase("<p STYLE='background: url({{ c }})'>", nameof(OutputPlacement.StyleAttribute), TestName = "Analyze_finds_data_in_styles(attribute, single quotes)")]
    [TestCase("<style>\n  .a { color: {{ c }}; }\n</style>", nameof(OutputPlacement.StyleElement), TestName = "Analyze_finds_data_in_styles(element)")]
    [TestCase("<style media=\"print\">.a{content:\"{{ c }}\"}</style>", nameof(OutputPlacement.StyleElement), TestName = "Analyze_finds_data_in_styles(element with attributes)")]
    public void Analyze_finds_data_in_styles(string template, string placement)
    {
        // By name: the placement type is internal, and a public test method can't take it.
        Assert.That(Placed(template).Single().Placement, Is.EqualTo(Enum.Parse<OutputPlacement>(placement)));
    }

    [TestCase("<style>.a{}</style><p>{{ c }}</p>", TestName = "Analyze_ignores_outputs_outside_styles(after the style element)")]
    [TestCase("<p style=\"color: red\" title=\"{{ c }}\">", TestName = "Analyze_ignores_outputs_outside_styles(after the style attribute)")]
    [TestCase("<stylesheet-note>{{ c }}</stylesheet-note>", TestName = "Analyze_ignores_outputs_outside_styles(element whose name starts with style)")]
    public void Analyze_ignores_outputs_outside_styles(string template)
    {
        Assert.That(Placed(template), Is.Empty);
    }

    [Test]
    public void Analyze_lists_sections_with_computed_names_without_a_name()
    {
        Assert.That(SectionsOf("{% section name %}"), Is.EqualTo(new[] { "(computed)|-|" }));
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
    public async Task Section_data_arguments_are_evaluated_where_the_tag_is()
    {
        var engine = new EngineHarness().WithSection("card", "[{{ vehicle.model }}|{{ n }}|{{ label }}|{{ outer }}]");
        var model = new JsonObject { ["records"] = new JsonArray(new JsonObject { ["model"] = "SUV" }, new JsonObject { ["model"] = "Sedan" }) };

        var html = await engine.RenderHtmlAsync("{% assign label = 'Hi' %}{% assign outer = 'x' %}{% for r in records %}{% section 'card', vehicle: r, n: forloop.index, label: label %}{% endfor %}", model);

        Assert.That(html, Is.EqualTo("[SUV|1|Hi|][Sedan|2|Hi|]"), "arguments are seen; the caller's other variables are not");
    }

    [Test]
    public async Task Section_arguments_do_not_leak_out_of_the_section()
    {
        var engine = new EngineHarness().WithSection("card", "{{ v }}");
        Assert.That(await engine.RenderHtmlAsync("{% section 'card', v: 'in' %}[{{ v }}]"), Is.EqualTo("in[]"));
    }

    [Test]
    public async Task Section_id_chooses_the_ids_content_and_is_not_a_variable()
    {
        var engine = new EngineHarness()
            .WithSection("hero", "{{ fields.h }}{{ id }}", fields: new JsonObject { ["h"] = "component" })
            .WithSection("hero", "{{ fields.h }}{{ id }}", fields: new JsonObject { ["h"] = "placed" }, id: "home-top");

        var html = await engine.RenderHtmlAsync("{% assign which = 'home-top' %}[{% section 'hero' %}][{% section 'hero', id: 'home-top' %}][{% section 'hero', id: which %}][{% section 'hero', id: 'other' %}]");

        Assert.That(html, Is.EqualTo("[component][placed][placed][component]"));
    }

    [Test]
    public async Task Variant_and_fields_win_over_arguments_of_the_same_name()
    {
        // Compiling refuses these names (layout.reserved_section_argument); the engine still never lets them replace the section's own.
        var engine = new EngineHarness().WithSection("hero", "{{ variant }}|{{ fields.h }}", variant: "split", fields: new JsonObject { ["h"] = "real" });
        Assert.That(await engine.RenderHtmlAsync("{% section 'hero', variant: 'fake', fields: 'fake' %}"), Is.EqualTo("split|real"));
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
        var request = new TemplateRenderRequest(template, new JsonObject(), engine.Partials, (_, _) => throw new InvalidCastException("boom"), "");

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
        var template = TemplateEngine.Create(TestEngine.Limits).Compile(new TemplateSource("layouts/t.liquid", "{{ 1 }}")).Template!;
        var request = new TemplateRenderRequest(new ForeignTemplate(), new JsonObject(), new Dictionary<string, ICompiledTemplate>(), (_, _) => null, "");

        Assert.That(async () => (await Engine.RenderAsync(request with { Template = template })).Html, Is.EqualTo("1"));
        Assert.That(() => Engine.RenderAsync(request), Throws.ArgumentException);
        Assert.That(() => Engine.Analyze(new ForeignTemplate()), Throws.ArgumentException);
    }

    private sealed class ForeignTemplate : ICompiledTemplate
    {
        public string Path => "layouts/foreign.liquid";
    }
}
