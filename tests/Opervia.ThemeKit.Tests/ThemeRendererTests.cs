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

        var result = ThemeRenderer.Compile(harness.Load(), TestEngine.Instance);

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

    // Compile: section ids and data arguments

    private const string CtaSchema = """{ "name": "cta", "variants": ["plain", "bold"], "fields": { "label": { "type": "text", "default": "Go" } } }""";

    private static RenderHarness WithCta(RenderHarness harness) => harness
        .With("components/cta/cta.schema.json", CtaSchema)
        .With("components/cta/cta.liquid", "<b>{{ fields.label }}</b>");

    [Test]
    public void Section_ids_are_collected_from_every_template()
    {
        using var harness = WithCta(new RenderHarness())
            .With("layouts/home.liquid", "{% section 'hero', id: 'home-top' %}{% section 'hero', id: 'home-top' %}")
            .With("snippets/card.liquid", "{% section 'cta', id: 'card-cta', vehicle: record %}{% section 'cta' %}");

        var compiled = ThemeRenderer.Compile(harness.Load(), TestEngine.Instance);

        Assert.That(compiled.Problems, Is.Empty);
        Assert.That(compiled.Renderer!.SectionIds, Is.EquivalentTo(new Dictionary<string, string> { ["home-top"] = "hero", ["card-cta"] = "cta" }));
    }

    [TestCase("{% section 'hero', id: 'Home-Top' %}", "lowercase letters and digits", TestName = "Layout_invalid_section_id(uppercase)")]
    [TestCase("{% section 'hero', id: 'home_top' %}", "lowercase letters and digits", TestName = "Layout_invalid_section_id(underscore)")]
    [TestCase("{% section 'hero', id: 'home--top' %}", "lowercase letters and digits", TestName = "Layout_invalid_section_id(double hyphen)")]
    [TestCase("{% section 'hero', id: '-top' %}", "lowercase letters and digits", TestName = "Layout_invalid_section_id(leading hyphen)")]
    [TestCase("{% section 'hero', id: 'top-' %}", "lowercase letters and digits", TestName = "Layout_invalid_section_id(trailing hyphen)")]
    [TestCase("{% section 'hero', id: 'home top' %}", "lowercase letters and digits", TestName = "Layout_invalid_section_id(space)")]
    [TestCase("{% section 'hero', id: '' %}", "lowercase letters and digits", TestName = "Layout_invalid_section_id(empty)")]
    [TestCase("{% section 'hero', id: 'top\n' %}", "lowercase letters and digits", TestName = "Layout_invalid_section_id(trailing newline)")]
    [TestCase("{% section 'hero', id: 'cta' %}", "is the name of a component", TestName = "Layout_invalid_section_id(a component's name)")]
    [TestCase("{% section 'hero', id: 'hero' %}", "is the name of a component", TestName = "Layout_invalid_section_id(its own component's name)")]
    [TestCase("{% section 'hero', id: page_id %}", "quoted string", TestName = "Layout_invalid_section_id(computed id)")]
    [TestCase("{% section 'hero', id: 5 %}", "quoted string", TestName = "Layout_invalid_section_id(number)")]
    [TestCase("{% section name, id: 'top' %}", "component name written as a quoted string", TestName = "Layout_invalid_section_id(computed name)")]
    [TestCase("{% section 'hero', id: 'top' %}{% section 'cta', id: 'top' %}", "already places component \"hero\"", TestName = "Layout_invalid_section_id(two components)")]
    public void Layout_invalid_section_id(string tags, string message)
    {
        using var harness = WithCta(new RenderHarness()).With("layouts/home.liquid", $"<p>\n{tags}");

        var problems = harness.CompileProblems();

        Assert.That(Codes(problems), Is.EqualTo(new[] { ("layouts/home.liquid:2", ProblemCodes.LayoutInvalidSectionId) }));
        Assert.That(problems[0].Message, Does.Contain(message));
    }

    [Test]
    public void An_id_with_an_unknown_component_is_only_an_unknown_section()
    {
        using var harness = new RenderHarness().With("layouts/home.liquid", "{% section 'nope', id: 'top' %}");

        var compiled = ThemeRenderer.Compile(harness.Load(), TestEngine.Instance);

        Assert.That(Codes(compiled.Problems), Is.EqualTo(new[] { ("layouts/home.liquid:1", ProblemCodes.LayoutUnknownSection) }));
    }

    [TestCase("fields")]
    [TestCase("variant")]
    [TestCase("site")]
    [TestCase("records")]
    [TestCase("record")]
    public void Layout_reserved_section_argument(string name)
    {
        using var harness = new RenderHarness().With("layouts/home.liquid", $"<p>\n\n{{% section 'hero', {name}: x %}}");

        var problems = harness.CompileProblems();

        Assert.That(Codes(problems), Is.EqualTo(new[] { ("layouts/home.liquid:3", ProblemCodes.LayoutReservedSectionArgument) }));
        Assert.That(problems[0].Message, Does.Contain($"\"{name}\" is a reserved name"));
    }

    [Test]
    public void A_reserved_name_passed_twice_is_reported_once_and_other_problems_too()
    {
        using var harness = new RenderHarness().With("layouts/home.liquid", "{% section 'hero', record: a, record: b, id: 'Bad', vehicle: v %}");

        Assert.That(Codes(harness.CompileProblems()), Is.EqualTo(new[]
        {
            ("layouts/home.liquid:1", ProblemCodes.LayoutReservedSectionArgument),
            ("layouts/home.liquid:1", ProblemCodes.LayoutInvalidSectionId),
        }));
    }

    [TestCase("vehicle")]
    [TestCase("records_count")]
    [TestCase("ids")]
    [TestCase("Record")]
    public void Other_argument_names_are_allowed(string name)
    {
        using var harness = new RenderHarness().With("layouts/home.liquid", $"{{% section 'hero', {name}: 1 %}}");
        Assert.That(harness.CompileProblems(), Is.Empty);
    }

    [Test]
    public void Section_tags_in_comments_are_not_checked()
    {
        using var harness = new RenderHarness().With("layouts/home.liquid", "{% comment %}{% section 'hero', id: 'BAD', record: x %}{% endcomment %}");
        Assert.That(harness.CompileProblems(), Is.Empty);
    }

    [Test]
    public void Defaults_unknown_section()
    {
        using var harness = new RenderHarness().With("theme.json", RenderHarness.Manifest.Replace("\"defaults\": {", "\"defaults\": { \"footer\": { \"variant\": \"plain\" },", StringComparison.Ordinal));

        var problems = harness.CompileProblems();

        Assert.That(Codes(problems), Is.EqualTo(new[] { ("theme.json", ProblemCodes.DefaultsUnknownSection) }));
        Assert.That(problems[0].Message, Does.Contain("no component or section id \"footer\""));
    }

    [Test]
    public void Defaults_may_be_keyed_by_a_section_id()
    {
        using var harness = new RenderHarness()
            .With("theme.json", RenderHarness.Manifest.Replace("\"defaults\": {", "\"defaults\": { \"home-top\": { \"variant\": \"full-bleed\" },", StringComparison.Ordinal))
            .With("snippets/card.liquid", "{% section 'hero', id: 'home-top' %}");

        Assert.That(harness.CompileProblems(), Is.Empty);
    }

    [Test]
    public void Defaults_unknown_variant_for_a_section_id()
    {
        using var harness = new RenderHarness()
            .With("theme.json", RenderHarness.Manifest.Replace("\"defaults\": {", "\"defaults\": { \"home-top\": { \"variant\": \"centered\" },", StringComparison.Ordinal))
            .With("snippets/card.liquid", "{% section 'hero', id: 'home-top' %}");

        var problems = harness.CompileProblems();

        Assert.That(Codes(problems), Is.EqualTo(new[] { ("theme.json", ProblemCodes.DefaultsUnknownVariant) }));
        Assert.That(problems[0].Message, Does.Contain("\"home-top\" places component \"hero\""));
    }

    [Test]
    public async Task Defaults_unknown_field_for_a_section_id_warns_when_compiling_and_keeps_the_value()
    {
        // Only compiling knows that "home-top" places hero, so this is found by Compile, not by the validator.
        using var harness = new RenderHarness()
            .With("theme.json", RenderHarness.Manifest.Replace("\"defaults\": {", "\"defaults\": { \"home-top\": { \"fields\": { \"headline\": \"Id\", \"tagline\": \"T\" } },", StringComparison.Ordinal))
            .With("components/hero/hero.liquid", "<h1>{{ fields.headline }}</h1><p>{{ fields.tagline }}</p>")
            .WithLayout("{% section 'hero', id: 'home-top' %}");
        var theme = harness.Load();

        var compiled = ThemeRenderer.Compile(theme, TestEngine.Instance);

        Assert.That(Codes(compiled.Problems), Is.EqualTo(new[] { ("theme.json", ProblemCodes.DefaultsUnknownField) }));
        Assert.That(compiled.Problems[0].Severity, Is.EqualTo(ProblemSeverity.Warning));
        Assert.That(compiled.Problems[0].Message, Does.StartWith("defaults.home-top.fields.tagline: component \"hero\" has no field \"tagline\" (its fields: headline, cta)."));
        Assert.That(compiled.Renderer, Is.Not.Null, "a warning doesn't stop the theme from rendering");

        var site = SiteResolver.Resolve(theme, SiteConfig.Empty, sectionIds: compiled.Renderer!.SectionIds).Site;
        var html = (await compiled.Renderer.RenderAsync("t", site, new System.Text.Json.Nodes.JsonObject())).Html;
        Assert.That(html, Is.EqualTo("<h1>Id</h1><p>T</p>"), "the value still reaches the template, as before the warning");
    }

    // Render: section ids and data arguments, end to end

    [Test]
    public async Task A_section_id_gets_its_own_site_values()
    {
        using var harness = new RenderHarness().WithLayout("{% section 'hero' %}|{% section 'hero', id: 'home-top' %}|{% section 'hero', id: 'home-bottom' %}");

        var html = await harness.RenderHtmlAsync(siteJson: """
            { "sections": {
                "hero": { "fields": { "cta": "All" } },
                "home-top": { "variant": "full-bleed", "fields": { "headline": "Top" } } } }
            """);

        Assert.That(html, Is.EqualTo(
            """<h1 class="split">Theme headline</h1><a>All</a>|<h1 class="full-bleed">Top</h1><a>All</a>|<h1 class="split">Theme headline</h1><a>All</a>"""));
    }

    // Render: richtext fields

    private const string RichTextSchema = """
        { "name": "hero", "variants": ["split"],
          "fields": {
            "body": { "type": "richtext", "default": "**Default**" },
            "plain": { "type": "text", "default": "*not markdown*" },
            "points": { "type": "list", "item": { "title": { "type": "text" }, "detail": { "type": "richtext" } } } } }
        """;

    private static RenderHarness WithRichText() => new RenderHarness()
        .With("components/hero/hero.schema.json", RichTextSchema)
        .With("components/hero/hero.liquid", "{{ fields.body }}|{{ fields.plain }}|{% for p in fields.points %}[{{ p.title }}:{{ p.detail }}]{% endfor %}")
        .WithLayout("{% section 'hero' %}");

    [Test]
    public async Task Richtext_defaults_are_markdown_too()
    {
        using var harness = WithRichText();
        Assert.That(await harness.RenderHtmlAsync(), Is.EqualTo("<p><strong>Default</strong></p>|*not markdown*|"));
    }

    [Test]
    public async Task Richtext_site_values_and_list_items_are_markdown()
    {
        using var harness = WithRichText();

        var html = await harness.RenderHtmlAsync(siteJson: """
            { "sections": { "hero": { "fields": {
                "body": "Visit [Example Motors](https://www.example.com) <script>",
                "plain": "<b>x</b>",
                "points": [ { "title": "*One*", "detail": "- a\n- b" }, { "title": "Two" } ] } } } }
            """);

        Assert.That(html, Is.EqualTo(
            "<p>Visit <a href=\"https://www.example.com\">Example Motors</a> &lt;script&gt;</p>|&lt;b&gt;x&lt;/b&gt;|"
            + "[*One*:<ul><li>a</li><li>b</li></ul>][Two:]"));
    }

    [Test]
    public async Task Richtext_in_a_section_id_and_the_site_values_stay_unchanged()
    {
        using var harness = WithRichText().WithLayout("{% section 'hero', id: 'top' %}{% section 'hero', id: 'top' %}");
        var site = harness.Site("""{ "sections": { "top": { "fields": { "body": "*a*" } } } }""");
        var renderer = harness.Compile();

        var first = await renderer.RenderAsync("t", site, RenderHarness.Inventory());
        var second = await renderer.RenderAsync("t", site, RenderHarness.Inventory());

        Assert.That(first.Html, Is.EqualTo("<p><em>a</em></p>|*not markdown*|<p><em>a</em></p>|*not markdown*|"));
        Assert.That(second.Html, Is.EqualTo(first.Html));
        Assert.That(site.Sections["top"].Fields["body"]!.GetValue<string>(), Is.EqualTo("*a*"));
    }

    [Test]
    public async Task Data_arguments_reach_the_component()
    {
        using var harness = new RenderHarness()
            .With("components/hero/hero.liquid", "<p>{{ vehicle.model }} {{ vehicle.price | money }} #{{ position }}</p>")
            .WithLayout("---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n{% for r in records %}{% section \"hero\", vehicle: r, position: forloop.index %}{% endfor %}");

        var html = await harness.RenderHtmlAsync(data: RenderHarness.Inventory());

        Assert.That(html, Is.EqualTo("<p>Alpha $32,990 #1</p><p>Beta $19.50 #2</p><p>Gamma $1,000 #3</p>"));
    }

    [Test]
    public async Task Data_arguments_are_encoded_like_any_other_value()
    {
        using var harness = new RenderHarness()
            .With("components/hero/hero.liquid", "<p title=\"{{ v.model }}\">{{ v.model }}</p>")
            .WithLayout("{% section 'hero', v: record %}");
        var data = JsonNode.Parse("""{ "inventory": [ { "slug": "x", "model": "<script>\"x\"</script>" } ] }""")!.AsObject();

        var html = await harness.Compile().RenderAsync("t", harness.Site(), data);
        Assert.That(html.Html, Is.EqualTo("<p title=\"\"></p>"), "record is not set in a layout without data");

        harness.WithLayout("---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"record\", \"key\": \"slug\" } }\n---\n{% section 'hero', v: record %}");
        var rendered = await harness.RenderHtmlAsync(data: data, recordKey: "x");
        Assert.That(rendered, Is.EqualTo("<p title=\"&lt;script&gt;&quot;x&quot;&lt;/script&gt;\">&lt;script&gt;&quot;x&quot;&lt;/script&gt;</p>"));
    }

    // Compile warnings

    [Test]
    public void Template_unsafe_url_warns_with_the_line_and_still_compiles()
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", "<p>\n<a href=\"{{ record.link }}\">x</a></p>");

        var result = ThemeRenderer.Compile(harness.Load(), TestEngine.Instance);

        var warning = result.Problems.Single();
        Assert.That((warning.Path, warning.Code, warning.Severity), Is.EqualTo(("snippets/card.liquid:2", ProblemCodes.TemplateUnsafeUrl, ProblemSeverity.Warning)));
        Assert.That(warning.Message, Does.Contain("href=\"{{ record.link }}\"").And.Contain("| safe_url"));
        Assert.That(result.Renderer, Is.Not.Null, "warnings don't block rendering");
    }

    [TestCase("<a href=\"{{ record.link | safe_url }}\">", TestName = "Template_unsafe_url_is_silent_when_safe_url_comes_last(alone)")]
    [TestCase("<a href=\"{{ record.link | strip | safe_url }}\">", TestName = "Template_unsafe_url_is_silent_when_safe_url_comes_last(after another filter)")]
    public void Template_unsafe_url_is_silent_when_safe_url_comes_last(string template)
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", template);
        Assert.That(harness.CompileProblems(), Is.Empty);
    }

    [Test]
    public void Template_unsafe_url_warns_when_a_filter_follows_safe_url()
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", "<a href=\"{{ record.link | safe_url | prepend: record.scheme }}\">");
        Assert.That(Codes(harness.CompileProblems()), Is.EqualTo(new[] { ("snippets/card.liquid:1", ProblemCodes.TemplateUnsafeUrl) }));
    }

    [TestCase("<img src=\"{{ record.photo | asset_url }}\">", TestName = "Template_unsafe_url_is_silent_for_url_safe_filters(asset_url last)")]
    [TestCase("{% assign link = record.link | safe_url %}<a href=\"{{ link }}\">", TestName = "Template_unsafe_url_is_silent_for_url_safe_filters(assigned with safe_url)")]
    [TestCase("{% assign photo = record.photo | asset_url %}<img src=\"{{ photo }}\">", TestName = "Template_unsafe_url_is_silent_for_url_safe_filters(assigned with asset_url)")]
    [TestCase("{% if record.photo %}{% assign u = record.photo | asset_url %}{% else %}{% assign u = record.link | safe_url %}{% endif %}{% assign u = u | safe_url %}<a href=\"{{ u }}\">", TestName = "Template_unsafe_url_is_silent_for_url_safe_filters(every assign safe)")]
    [TestCase("{% for r in records %}{% assign link = r.link | safe_url %}<a href=\"{{ link }}\">{% endfor %}", TestName = "Template_unsafe_url_is_silent_for_url_safe_filters(assigned in the loop body)")]
    public void Template_unsafe_url_is_silent_for_url_safe_filters(string template)
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", template);
        Assert.That(harness.CompileProblems(), Is.Empty);
    }

    [TestCase("{% assign link = record.link | strip %}<a href=\"{{ link }}\">", TestName = "Template_unsafe_url_warns_for_assigned_variables(assign without a safe filter)")]
    [TestCase("{% assign link = record.link %}<a href=\"{{ link }}\">", TestName = "Template_unsafe_url_warns_for_assigned_variables(assign without filters)")]
    [TestCase("{% assign link = record.link | safe_url %}{% assign link = record.other %}<a href=\"{{ link }}\">", TestName = "Template_unsafe_url_warns_for_assigned_variables(one assign not safe)")]
    [TestCase("{% for r in records %}<a href=\"{{ link }}\">{% assign link = r.link %}{% endfor %}", TestName = "Template_unsafe_url_warns_for_assigned_variables(set unsafely later in the loop)")]
    [TestCase("{% if record %}{% assign link = record.link | safe_url %}{% endif %}<a href=\"{{ link }}\">", TestName = "Template_unsafe_url_warns_for_assigned_variables(assigned only in a branch)")]
    [TestCase("{% assign link = record.link | safe_url %}<a href=\"{{ link | strip }}\">", TestName = "Template_unsafe_url_warns_for_assigned_variables(output's own last filter not safe)")]
    public void Template_unsafe_url_warns_for_assigned_variables(string template)
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", template);
        Assert.That(Codes(harness.CompileProblems()), Is.EqualTo(new[] { ("snippets/card.liquid:1", ProblemCodes.TemplateUnsafeUrl) }));
    }

    [TestCase("javascript:alert(1)")]
    [TestCase("JAVASCRIPT:alert(1)")]
    [TestCase("data:text/html,<script>alert(1)</script>")]
    [TestCase("//evil.example.com/x.js")]
    [TestCase("\\\\evil.example.com\\x.js")]
    [TestCase(" javascript:alert(1)")]
    [TestCase("&#106;avascript:alert(1)")]
    public async Task Asset_url_output_is_always_a_safe_path_under_assets(string hostile)
    {
        // Why template.unsafe_url accepts asset_url last: whatever the data, the URL is a path under /assets/.
        var model = new JsonObject { ["record"] = new JsonObject { ["photo"] = hostile } };
        var url = System.Net.WebUtility.HtmlDecode(await new EngineHarness().RenderHtmlAsync("{{ record.photo | asset_url }}", model));

        Assert.That(url, Does.StartWith("/assets/").And.Not.StartWith("/assets//"));
        Assert.That(url, Does.Not.Contain(":").And.Not.Contain("\\"));
        Assert.That(UrlRules.IsSafe(url), Is.True, url);
    }

    [TestCase("<p style=\"color: {{ record.color }}\">", TestName = "Template_data_in_style_warns(attribute)")]
    [TestCase("<style>.card { color: {{ record.color }}; }</style>", TestName = "Template_data_in_style_warns(element)")]
    [TestCase("<p style=\"color: {{ site.tokens.density }}\">", TestName = "Template_data_in_style_warns(even token values)")]
    public void Template_data_in_style_warns(string template)
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", template);

        var problems = harness.CompileProblems();

        Assert.That(problems.Select(p => (p.Path, p.Code, p.Severity)), Is.EqualTo(new[] { ("snippets/card.liquid:1", ProblemCodes.TemplateDataInStyle, ProblemSeverity.Warning) }));
        Assert.That(problems[0].Message, Does.Contain("theme_styles"));
    }

    [Test]
    public void Warnings_alone_leave_the_theme_valid()
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", "<a href=\"{{ record.link }}\" style=\"color: {{ record.color }}\">");

        var check = ThemeCheck.Run(harness.Theme.Root, TestEngine.Instance);

        Assert.That(check.Warnings.Select(p => p.Code), Is.EquivalentTo(new[] { ProblemCodes.TemplateUnsafeUrl, ProblemCodes.TemplateDataInStyle }));
        Assert.That((check.IsValid, check.Renderer is not null), Is.EqualTo((true, true)));
    }

    [Test]
    public void Problem_text_marks_warnings()
    {
        Assert.That(new Problem("a.liquid:3", "template.unsafe_url", "m", ProblemSeverity.Warning).ToString(), Is.EqualTo("a.liquid:3: template.unsafe_url: warning: m"));
        Assert.That(new Problem("a.liquid:3", "template.parse_error", "m").ToString(), Is.EqualTo("a.liquid:3: template.parse_error: m"));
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

    // Fonts

    private static RenderHarness WithFonts() => new RenderHarness()
        .With("assets/fonts/oswald-400.woff2", "woff2")
        .With("assets/fonts/oswald-700.woff2", "woff2")
        .With("assets/fonts/merri weather.woff2", "woff2")
        .With("theme.json", """
            { "formatVersion": 1, "name": "t", "version": "0.1.0",
              "tokens": {
                "font.heading": { "type": "font", "default": "Oswald", "options": [
                  { "name": "Oswald", "files": [ { "path": "fonts/oswald-400.woff2" }, { "path": "fonts/oswald-700.woff2", "weight": 700, "style": "italic" } ] },
                  { "name": "Merriweather", "fallback": "serif", "files": [ { "path": "fonts/merri weather.woff2" } ] },
                  "Inter" ] },
                "font.body": { "type": "font", "default": "Oswald", "options": [
                  { "name": "Oswald", "files": [ { "path": "fonts/oswald-400.woff2" } ] }, { "name": "Mono", "fallback": "monospace" } ] },
                "font.free": { "type": "font", "default": "Open Sans" } } }
            """)
        .WithLayout("{% theme_styles %}");

    private const string Oswald400 = """@font-face{font-family:"Oswald";src:url("/assets/fonts/oswald-400.woff2") format("woff2");font-weight:400;font-style:normal;font-display:swap}""";
    private const string Oswald700 = """@font-face{font-family:"Oswald";src:url("/assets/fonts/oswald-700.woff2") format("woff2");font-weight:700;font-style:italic;font-display:swap}""";

    [Test]
    public async Task Theme_styles_writes_font_faces_for_the_chosen_options_only()
    {
        using var harness = WithFonts();

        Assert.That(await harness.RenderHtmlAsync(), Is.EqualTo(
            $"<style>{Oswald400}\n{Oswald700}\n"
            + ":root{--font-heading:\"Oswald\",sans-serif;--font-body:\"Oswald\",sans-serif;--font-free:\"Open Sans\",sans-serif;}</style>"));
    }

    [Test]
    public async Task Theme_styles_follows_the_sites_font_choice()
    {
        using var harness = WithFonts();

        var html = await harness.RenderHtmlAsync(siteJson: """{ "tokens": { "font.heading": "Merriweather", "font.body": "Mono", "font.free": "Lato" } }""");

        Assert.That(html, Is.EqualTo(
            """<style>@font-face{font-family:"Merriweather";src:url("/assets/fonts/merri%20weather.woff2") format("woff2");font-weight:400;font-style:normal;font-display:swap}"""
            + "\n:root{--font-heading:\"Merriweather\",serif;--font-body:\"Mono\",monospace;--font-free:\"Lato\",sans-serif;}</style>"));
    }

    [Test]
    public async Task Theme_styles_writes_a_string_font_option_with_the_default_fallback()
    {
        using var harness = WithFonts();

        var html = await harness.RenderHtmlAsync(siteJson: """{ "tokens": { "font.heading": "Inter", "font.body": "Mono" } }""");

        Assert.That(html, Is.EqualTo("<style>:root{--font-heading:\"Inter\",sans-serif;--font-body:\"Mono\",monospace;--font-free:\"Open Sans\",sans-serif;}</style>"));
    }

    [Test]
    public async Task A_host_font_file_that_is_not_in_the_theme_is_a_render_error()
    {
        // A host may compile a theme without validating it; the files are checked again when styles are written.
        using var harness = WithFonts();
        var site = harness.Site();
        var interSite = harness.Site("""{ "tokens": { "font.heading": "Inter" } }""");
        File.Delete(Path.Combine(harness.Theme.Root, "assets", "fonts", "oswald-700.woff2"));
        var compiled = ThemeRenderer.Compile(ThemeLoader.Load(harness.Theme.Root).Theme!, TestEngine.Instance);
        Assert.That(compiled.Problems, Is.Empty, "compiling doesn't validate theme.json");

        var result = await compiled.Renderer!.RenderAsync("t", site, RenderHarness.Inventory());

        Assert.That(result.Problems.Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.RenderError }));
        Assert.That(result.Problems[0].Message, Does.Contain("font.heading"));
        Assert.That((await compiled.Renderer.RenderAsync("t", interSite, RenderHarness.Inventory())).Problems, Is.Empty, "other options still render");
    }

    [Test]
    public async Task An_invalid_fallback_in_an_unvalidated_theme_is_a_render_error()
    {
        using var harness = new RenderHarness().WithLayout("{% theme_styles %}").With("theme.json", """
            { "formatVersion": 1, "name": "t", "version": "0.1.0",
              "tokens": { "font.heading": { "type": "font", "default": "Oswald", "options": [ { "name": "Oswald", "fallback": "x;}</style><script>" } ] } } }
            """);
        var theme = ThemeLoader.Load(harness.Theme.Root).Theme!;
        Assert.That(ThemeValidator.Validate(theme).Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.TokenInvalidFontOption }));
        var compiled = ThemeRenderer.Compile(theme, TestEngine.Instance);
        var site = SiteResolver.Resolve(theme, SiteLoader.Parse("{}").Site!, sectionIds: compiled.Renderer!.SectionIds).Site;

        var result = await compiled.Renderer.RenderAsync("t", site, RenderHarness.Inventory());

        Assert.That(result.Problems.Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.RenderError }));
        Assert.That(result.Html, Is.Null);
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

    // site.url and absolute_url (supplied by the host, never by site.json)

    private const string Origin = "https://www.example.com";

    private static async Task<RenderResult> RenderWithUrlAsync(string layout, string? url, string siteJson = "{}")
    {
        using var harness = new RenderHarness().WithLayout(layout);
        return await harness.Compile().RenderAsync("t", harness.Site(siteJson) with { Url = url });
    }

    [TestCase("{{ '/inventory' | absolute_url }}", Origin, "https://www.example.com/inventory", TestName = "Absolute_url(path)")]
    [TestCase("{{ '/' | absolute_url }}", Origin, "https://www.example.com/", TestName = "Absolute_url(root)")]
    [TestCase("{{ '/a?b=1#c' | absolute_url }}", Origin, "https://www.example.com/a?b=1#c", TestName = "Absolute_url(query and fragment)")]
    [TestCase("{{ '/inventory' | absolute_url }}", "https://www.example.com/", "https://www.example.com/inventory", TestName = "Absolute_url(host value with a trailing slash)")]
    [TestCase("{{ 'https://cdn.example.com/a.png' | absolute_url }}", Origin, "https://cdn.example.com/a.png", TestName = "Absolute_url(absolute URL unchanged)")]
    [TestCase("{{ '//cdn.example.com/a.png' | absolute_url }}", Origin, "//cdn.example.com/a.png", TestName = "Absolute_url(scheme-relative unchanged)")]
    [TestCase("{{ 'page?x=1' | absolute_url }}", Origin, "page?x=1", TestName = "Absolute_url(relative without slash unchanged)")]
    [TestCase("{{ 'mailto:sales@example.com' | absolute_url }}", Origin, "mailto:sales@example.com", TestName = "Absolute_url(mailto unchanged)")]
    [TestCase("{{ 'javascript:alert(1)' | absolute_url }}", Origin, "", TestName = "Absolute_url(unsafe becomes empty)")]
    [TestCase("{{ '/my page' | absolute_url }}", Origin, "", TestName = "Absolute_url(path with a space is unsafe)")]
    [TestCase("{{ '/inventory' | absolute_url }}", null, "/inventory", TestName = "Absolute_url(no site URL: path unchanged)")]
    [TestCase("{{ 'javascript:alert(1)' | absolute_url }}", null, "", TestName = "Absolute_url(no site URL: unsafe still empty)")]
    [TestCase("{{ '/a' | asset_url | absolute_url }}", Origin, "https://www.example.com/assets/a", TestName = "Absolute_url(after asset_url)")]
    [TestCase("[{{ site.url }}]", Origin, "[https://www.example.com]", TestName = "Site_url(in the model)")]
    [TestCase("[{{ site.url }}]", "https://www.example.com/", "[https://www.example.com]", TestName = "Site_url(without the trailing slash)")]
    [TestCase("[{{ site.url }}]", null, "[]", TestName = "Site_url(none)")]
    public async Task Absolute_url(string layout, string? url, string expected)
    {
        var result = await RenderWithUrlAsync(layout, url);
        Assert.That(result.Problems, Is.Empty);
        Assert.That(System.Net.WebUtility.HtmlDecode(result.Html), Is.EqualTo(expected));
    }

    [Test]
    public async Task Site_url_is_never_read_from_site_json()
    {
        var result = await RenderWithUrlAsync("[{{ site.url }}][{{ '/a' | absolute_url }}]", url: null, siteJson: """{ "url": "https://evil.example.com" }""");
        Assert.That(result.Html, Is.EqualTo("[][/a]"));
    }

    [TestCase("javascript:alert(1)")]
    [TestCase("https://www.example.com/shop")]
    [TestCase("www.example.com")]
    [TestCase("")]
    public async Task A_host_url_that_is_not_an_origin_is_a_render_error(string url)
    {
        var result = await RenderWithUrlAsync("{{ site.url }}", url);

        Assert.That(result.Html, Is.Null);
        Assert.That(Codes(result.Problems), Is.EqualTo(new[] { ("layouts/t.liquid", ProblemCodes.RenderError) }));
        Assert.That(result.Problems[0].Message, Does.Contain("not an http or https origin"));
    }

    [TestCase("<a href=\"{{ record.link | absolute_url }}\">", TestName = "Template_unsafe_url_is_silent_for_absolute_url(last)")]
    [TestCase("{% assign link = record.link | absolute_url %}<a href=\"{{ link }}\">", TestName = "Template_unsafe_url_is_silent_for_absolute_url(assigned)")]
    public void Template_unsafe_url_is_silent_for_absolute_url(string template)
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", template);
        Assert.That(harness.CompileProblems(), Is.Empty);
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
        var renderer = ThemeRenderer.Compile(theme, TestEngine.Instance).Renderer!;
        var site = SiteResolver.Resolve(theme, SiteConfig.Empty).Site;
        var data = JsonNode.Parse("""{ "inventory": [ { "slug": "s", "year": 2024, "make": "Example", "model": "SUV", "price": 32990 } ] }""")!.AsObject();

        var html = (await renderer.RenderAsync("home", site, data)).Html;

        Assert.That(html, Does.Contain("--color-primary:#C8102E;"));
        Assert.That(html, Does.Contain("<h1>Find your next car</h1>"));
        Assert.That(html, Does.Contain("<h2>2024 Example SUV</h2>"));
        Assert.That(html, Does.Contain("<p>$32,990</p>"));
    }
}
