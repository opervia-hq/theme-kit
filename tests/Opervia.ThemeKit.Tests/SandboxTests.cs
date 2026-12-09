using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// AGENTS.md §6: every sandbox and safety rule has a test here, grouped by rule number.
/// Rules 1–4 are engine behaviour and go through <see cref="ITemplateEngine"/> only; rules 5–6 belong to the theme renderer.
/// </summary>
public class SandboxTests
{
    private const string Script = "<script>alert(1)</script>";
    private const string Escaped = "&lt;script&gt;alert(1)&lt;/script&gt;";

    private static JsonObject Model(string json) => JsonNode.Parse(json)!.AsObject();

    /// <summary>
    /// Renders and asserts it was stopped with exactly one problem at the template's path. The code says which limit
    /// stopped it, without timing anything: every engine here has a deadline (30 s at most, <see cref="TestEngine"/>),
    /// so a limit that didn't work would show up as <c>render.timeout</c>, never as a hang.
    /// </summary>
    private static async Task<Problem> AssertStops(EngineHarness engine, string template, string expectedCode, JsonObject? model = null)
    {
        var result = await Task.Run(() => engine.RenderAsync(template, model));

        Assert.That(result.Html, Is.Null);
        Assert.That(result.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("layouts/t.liquid", expectedCode) }));
        return result.Problems[0];
    }

    // §6.1 Encode all output.

    [Test]
    public async Task Rule1_script_in_model_data_renders_escaped()
    {
        var html = await new EngineHarness().RenderHtmlAsync("{{ record.model }}|{{ site.brand.tagline }}", Model($$"""
            { "record": { "model": "{{Script.Replace("/", "\\/")}}" }, "site": { "brand": { "tagline": "{{Script.Replace("/", "\\/")}}" } } }
            """));

        Assert.That(html, Is.EqualTo($"{Escaped}|{Escaped}"));
    }

    [Test]
    public async Task Rule1_script_in_section_fields_renders_escaped()
    {
        var engine = new EngineHarness().WithSection("hero", "{{ fields.headline }}", fields: new JsonObject { ["headline"] = Script });
        Assert.That(await engine.RenderHtmlAsync("{% section 'hero' %}"), Is.EqualTo(Escaped));
    }

    [Test]
    public async Task Rule1_script_passed_to_a_snippet_renders_escaped()
    {
        var engine = new EngineHarness().WithPartial("card", "{{ value }}");
        Assert.That(await engine.RenderHtmlAsync("{% render 'card', value: x %}", new JsonObject { ["x"] = Script }), Is.EqualTo(Escaped));
    }

    [Test]
    public async Task Rule1_captured_data_is_escaped_exactly_once()
    {
        // capture stores its output already encoded; writing it out must not encode it again (no &amp;lt;). A filter
        // works on the visible text, markup included, and its result is ordinary text, encoded once.
        var html = await new EngineHarness().RenderHtmlAsync("{% capture c %}<b>{{ x }}</b>{% endcapture %}{{ c }}|{{ c | upcase }}", new JsonObject { ["x"] = Script });

        Assert.That(html, Is.EqualTo($"<b>{Escaped}</b>|&lt;B&gt;&lt;SCRIPT&gt;ALERT(1)&lt;/SCRIPT&gt;&lt;/B&gt;"));
        Assert.That(html, Does.Not.Contain("&amp;"));
    }

    private const string Captured = "{% capture c %}{{ x }}{% endcapture %}";

    // A string filter on a captured value gives the same output as on the raw value: the visible text, encoded once.
    [TestCase("truncate: 9")]
    [TestCase("truncate: 7, ''")]
    [TestCase("truncate: 30")]
    [TestCase("truncatewords: 2")]
    [TestCase("strip_html")]
    [TestCase("strip_newlines")]
    [TestCase("newline_to_br")]
    [TestCase("downcase")]
    [TestCase("upcase")]
    [TestCase("capitalize")]
    [TestCase("replace: '&', 'and'")]
    [TestCase("replace_first: 'Jerry', 'J'")]
    [TestCase("remove: '<b>'")]
    [TestCase("append: '!'")]
    [TestCase("prepend: '>'")]
    [TestCase("slice: 4, 3")]
    [TestCase("split: ' ' | join: '_'")]
    [TestCase("strip")]
    [TestCase("escape")]
    [TestCase("escape_once")]
    [TestCase("url_encode")]
    [TestCase("size")]
    [TestCase("raw")]
    [TestCase("default: 'none'")]
    [TestCase("strip_html | truncate: 8")]
    public async Task Rule1_filters_on_captured_text_match_the_raw_value(string filters)
    {
        var model = new JsonObject { ["x"] = "  Tom & <b>Jerry</b>\nCafé « Crème » 'n' \"Co\"  " };
        var engine = new EngineHarness();

        var raw = await engine.RenderHtmlAsync($"{{{{ x | {filters} }}}}", model);
        var captured = await engine.RenderHtmlAsync($"{Captured}{{{{ c | {filters} }}}}", model);

        Assert.That(captured, Is.EqualTo(raw));
    }

    [TestCase("truncate: 9", "Tom &amp; ...", TestName = "Rule1_filters_on_captured_text(truncate never cuts an entity)")]
    [TestCase("strip_html", "Tom &amp; Jerry", TestName = "Rule1_filters_on_captured_text(strip_html encodes once)")]
    [TestCase("truncatewords: 2", "Tom &amp;...", TestName = "Rule1_filters_on_captured_text(truncatewords)")]
    [TestCase("downcase", "tom &amp; &lt;b&gt;jerry&lt;/b&gt;", TestName = "Rule1_filters_on_captured_text(downcase)")]
    public async Task Rule1_filters_on_captured_text(string filters, string expected)
    {
        var html = await new EngineHarness().RenderHtmlAsync($"{Captured}{{{{ c | {filters} }}}}", new JsonObject { ["x"] = "Tom & <b>Jerry</b>" });
        Assert.That(html, Is.EqualTo(expected));
    }

    // Fluid's own captured value kept "don't encode" through its string filters, so these wrote x unencoded.
    [TestCase("{{ c | append: x }}", TestName = "Rule1_filter_arguments_on_captured_text_are_encoded(append)")]
    [TestCase("{{ c | prepend: x }}", TestName = "Rule1_filter_arguments_on_captured_text_are_encoded(prepend)")]
    [TestCase("{{ c | replace: 'a', x }}", TestName = "Rule1_filter_arguments_on_captured_text_are_encoded(replace)")]
    [TestCase("{{ c | replace_first: 'a', x }}", TestName = "Rule1_filter_arguments_on_captured_text_are_encoded(replace_first)")]
    [TestCase("{{ c | truncate: 2, x }}", TestName = "Rule1_filter_arguments_on_captured_text_are_encoded(truncate)")]
    [TestCase("{{ c | upcase | append: x }}", TestName = "Rule1_filter_arguments_on_captured_text_are_encoded(after another filter)")]
    [TestCase("{{ 'z' | append: c | append: x }}", TestName = "Rule1_filter_arguments_on_captured_text_are_encoded(as an argument)")]
    public async Task Rule1_filter_arguments_on_captured_text_are_encoded(string output)
    {
        var html = await new EngineHarness().RenderHtmlAsync("{% capture c %}abc{% endcapture %}" + output, new JsonObject { ["x"] = Script });

        Assert.That(html, Does.Contain(Escaped));
        Assert.That(html, Does.Not.Contain("<"));
    }

    [Test]
    public async Task Rule1_captured_text_compares_as_its_visible_text()
    {
        var template = Captured + "{% assign a = c %}{{ a }}|{% if c == x %}eq{% endif %}{% if c == 'Tom &amp; Jerry' %}encoded{% endif %}|"
            + "{% if c contains '& J' %}has{% endif %}|{{ c.size }}|{{ c.first }}|{% case c %}{% when x %}when{% endcase %}|"
            + "{% capture e %}  {% endcapture %}{% if e == blank %}blank{% endif %}{% if e %}+truthy{% endif %}|"
            + "{% capture n %}{{ 2 }}{% endcapture %}{{ n | plus: 1 }}";

        var html = await new EngineHarness().RenderHtmlAsync(template, new JsonObject { ["x"] = "Tom & Jerry" });

        Assert.That(html, Is.EqualTo("Tom &amp; Jerry|eq|has|11|T|when|blank+truthy|3"));
    }

    [Test]
    public async Task Rule1_captured_text_keeps_its_markup_when_written_out_anywhere()
    {
        // Nested captures, a snippet argument and a capture left by break: written unchanged, filtered as text.
        var engine = new EngineHarness().WithPartial("card", "{{ v }}|{{ v | strip_html }}");
        var template = "{% capture c %}<b>{{ x }}</b>{% endcapture %}{% capture d %}<i>{{ c }}</i>{% endcapture %}{{ d }}|"
            + "{% render 'card', v: c %}|"
            + "{% for i in (1..3) %}{% capture f %}{{ x }}{% break %}{% endcapture %}{% endfor %}{{ f | size }}";

        var html = await engine.RenderHtmlAsync(template, new JsonObject { ["x"] = "a&b" });

        Assert.That(html, Is.EqualTo("<i><b>a&amp;b</b></i>|<b>a&amp;b</b>|a&amp;b|3"));
    }

    // §6.2 Neutralize raw.

    [Test]
    public async Task Rule2_raw_filter_does_not_bypass_encoding()
    {
        Assert.That(await new EngineHarness().RenderHtmlAsync("{{ x | raw }}", new JsonObject { ["x"] = Script }), Is.EqualTo(Escaped));
    }

    // §6.2 Rich text: only the Markdown subset's HTML is written unencoded, and anything a filter makes from it is encoded.

    private static EngineHarness RichText(string template, string markdown = "**Hi** [x](/a)") =>
        new EngineHarness().WithSection("hero", template, fields: new JsonObject { ["body"] = HtmlFragment.NodeFromMarkdown(markdown) });

    [Test]
    public async Task Rule2_richtext_is_written_as_subset_html()
    {
        Assert.That(await RichText("{{ fields.body }}").RenderHtmlAsync("{% section 'hero' %}"), Is.EqualTo("<p><strong>Hi</strong> <a href=\"/a\">x</a></p>"));
        Assert.That(await RichText("{{ fields.body }}", Script).RenderHtmlAsync("{% section 'hero' %}"), Is.EqualTo($"<p>{Escaped}</p>"));
    }

    [TestCase("{{ fields.body | append: x }}", TestName = "Rule2_filters_on_richtext_encode(append)")]
    [TestCase("{{ fields.body | prepend: x }}", TestName = "Rule2_filters_on_richtext_encode(prepend)")]
    [TestCase("{{ fields.body | replace: 'Hi', x }}", TestName = "Rule2_filters_on_richtext_encode(replace)")]
    [TestCase("{{ fields.body | replace_first: 'Hi', x }}", TestName = "Rule2_filters_on_richtext_encode(replace_first)")]
    [TestCase("{{ fields.body | replace_last: 'Hi', x }}", TestName = "Rule2_filters_on_richtext_encode(replace_last)")]
    [TestCase("{{ fields.body | truncate: 5, x }}", TestName = "Rule2_filters_on_richtext_encode(truncate)")]
    [TestCase("{{ fields.body | raw | append: x }}", TestName = "Rule2_filters_on_richtext_encode(raw)")]
    [TestCase("{{ fields.body | upcase | append: x }}", TestName = "Rule2_filters_on_richtext_encode(upcase)")]
    public async Task Rule2_filters_on_richtext_encode(string template)
    {
        var html = await RichText(template).RenderHtmlAsync("{% section 'hero', x: x %}", new JsonObject { ["x"] = Script });

        Assert.That(html, Does.Not.Contain("<"), "the subset's tags and the data are both encoded");
        Assert.That(html, Does.Contain("&lt;"));
    }

    [Test]
    public async Task Rule2_richtext_can_be_assigned_captured_and_tested()
    {
        var template = "{% assign b = fields.body %}{{ b }}|{% capture c %}{{ fields.body }}{% endcapture %}{{ c }}|"
            + "{% if fields.body contains '<em>' %}yes{% endif %}|{{ fields.body.size }}|{{ fields.body | default: 'none' }}|"
            + "{% if fields.body == b %}same{% endif %}{% if fields.body == '<p><em>a</em></p>' %}+text{% endif %}{% if fields.body == 'x' %}wrong{% endif %}";

        var html = await RichText(template, "*a*").RenderHtmlAsync("{% section 'hero' %}");

        Assert.That(html, Is.EqualTo("<p><em>a</em></p>|<p><em>a</em></p>|yes|17|<p><em>a</em></p>|same+text"));
    }

    [Test]
    public async Task Rule2_data_cannot_pose_as_richtext()
    {
        var fields = JsonNode.Parse($$"""{ "body": { "Html": "{{Script.Replace("/", "\\/")}}" }, "text": "<p>x</p>" }""")!.AsObject();
        var engine = new EngineHarness().WithSection("hero", "{{ fields.body.Html }}|{{ fields.text }}", fields: fields);

        Assert.That(await engine.RenderHtmlAsync("{% section 'hero' %}"), Is.EqualTo($"{Escaped}|&lt;p&gt;x&lt;/p&gt;"));
    }

    [TestCase("{{ x | markdown }}", "**Hi** <script>", "<p><strong>Hi</strong> &lt;script&gt;</p>", TestName = "Markdown_filter(subset)")]
    [TestCase("{{ x | markdown }}", "[x](javascript:alert(1))", "<p>x</p>", TestName = "Markdown_filter(unsafe link)")]
    [TestCase("{{ missing | markdown }}", "", "", TestName = "Markdown_filter(nil)")]
    [TestCase("{{ 5 | markdown }}", "", "<p>5</p>", TestName = "Markdown_filter(number)")]
    [TestCase("{{ x | markdown | append: x }}", "*a*", "&lt;p&gt;&lt;em&gt;a&lt;/em&gt;&lt;/p&gt;*a*", TestName = "Markdown_filter(then another filter)")]
    [TestCase("{{ x | markdown | markdown }}", "*a*", "<p>&lt;p&gt;&lt;em&gt;a&lt;/em&gt;&lt;/p&gt;</p>", TestName = "Markdown_filter(twice)")]
    public async Task Markdown_filter(string template, string markdown, string expected)
    {
        Assert.That(await new EngineHarness().RenderHtmlAsync(template, new JsonObject { ["x"] = markdown }), Is.EqualTo(expected));
    }

    // markdown on each kind of value in the data: text and numbers are Markdown; nothing else has text to render,
    // and the engine's own way of printing it (e.g. {"a"=>1}) must not reach the page.
    [TestCase("\"*a*\"", "<p><em>a</em></p>", TestName = "Markdown_filter_value_kind(string)")]
    [TestCase("\"\"", "", TestName = "Markdown_filter_value_kind(empty string)")]
    [TestCase("32990", "<p>32990</p>", TestName = "Markdown_filter_value_kind(integer)")]
    [TestCase("-12.5", "<p>-12.5</p>", TestName = "Markdown_filter_value_kind(decimal)")]
    [TestCase("null", "", TestName = "Markdown_filter_value_kind(null)")]
    [TestCase("true", "", TestName = "Markdown_filter_value_kind(true)")]
    [TestCase("false", "", TestName = "Markdown_filter_value_kind(false)")]
    [TestCase("[]", "", TestName = "Markdown_filter_value_kind(empty array)")]
    [TestCase("[\"*a*\", 1]", "", TestName = "Markdown_filter_value_kind(array)")]
    [TestCase("{}", "", TestName = "Markdown_filter_value_kind(empty object)")]
    [TestCase("{ \"a\": 1, \"b\": \"*x*\" }", "", TestName = "Markdown_filter_value_kind(object)")]
    public async Task Markdown_filter_value_kind(string json, string expected)
    {
        var model = new JsonObject { ["x"] = JsonNode.Parse(json) };

        Assert.That(await new EngineHarness().RenderHtmlAsync("[{{ x | markdown }}]", model), Is.EqualTo($"[{expected}]"));
    }

    [TestCase("{{ true | markdown }}", "", TestName = "Markdown_filter_literal(boolean)")]
    [TestCase("{{ 'a,b' | split: ',' | markdown }}", "", TestName = "Markdown_filter_literal(array from a filter)")]
    [TestCase("{{ x.missing | markdown }}", "", TestName = "Markdown_filter_literal(missing property)")]
    [TestCase("{{ x | markdown | size }}", "0", TestName = "Markdown_filter_literal(result of an object is empty)")]
    public async Task Markdown_filter_literal(string template, string expected)
    {
        var model = new JsonObject { ["x"] = new JsonObject { ["a"] = 1 } };

        Assert.That(await new EngineHarness().RenderHtmlAsync(template, model), Is.EqualTo(expected));
    }

    // safe_url: the one URL rule (UrlRules), as a filter.

    [TestCase("https://example.com/a?b=1", "https://example.com/a?b=1")]
    [TestCase("/inventory", "/inventory")]
    [TestCase("mailto:sales@example.com", "mailto:sales@example.com")]
    [TestCase("tel:+15551234567", "tel:+15551234567")]
    [TestCase("javascript:alert(1)", "")]
    [TestCase("JaVaScRiPt:alert(1)", "")]
    [TestCase("data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==", "")]
    [TestCase("java\tscript:alert(1)", "")]
    public async Task Safe_url_filter_keeps_safe_urls_and_drops_others(string url, string expected)
    {
        var html = await new EngineHarness().RenderHtmlAsync("<a href=\"{{ u | safe_url }}\">", new JsonObject { ["u"] = url });
        Assert.That(html, Is.EqualTo($"<a href=\"{System.Text.Encodings.Web.HtmlEncoder.Default.Encode(expected)}\">"));
    }

    // §6.3 Limits: each stops the render with its own problem code, never hangs.

    [Test]
    public async Task Rule3_snippet_that_renders_itself_hits_max_recursion()
    {
        var engine = new EngineHarness().WithPartial("loop", "{% render 'loop' %}");
        await AssertStops(engine, "{% render 'loop' %}", ProblemCodes.RenderMaxRecursionExceeded);
    }

    [Test]
    public async Task Rule3_section_that_renders_itself_hits_max_recursion()
    {
        var engine = new EngineHarness().WithSection("hero", "x{% section 'hero' %}");
        await AssertStops(engine, "{% section 'hero' %}", ProblemCodes.RenderMaxRecursionExceeded);
    }

    [TestCase(15, true, TestName = "Rule3_max_recursion_is_20(15 levels render)")]
    [TestCase(25, false, TestName = "Rule3_max_recursion_is_20(25 levels stop)")]
    public async Task Rule3_max_recursion_is_20(int depth, bool renders)
    {
        var engine = new EngineHarness().WithPartial("nest", $"{{% if level < {depth} %}}{{% assign next = level | plus: 1 %}}{{% render 'nest', level: next %}}{{% else %}}deep{{% endif %}}");
        const string template = "{% render 'nest', level: 1 %}";

        if (renders)
        {
            Assert.That(await engine.RenderHtmlAsync(template), Is.EqualTo("deep"));
        }
        else
        {
            await AssertStops(engine, template, ProblemCodes.RenderMaxRecursionExceeded);
        }
    }

    [Test]
    public async Task Rule3_nested_loops_hit_max_steps()
    {
        var problem = await AssertStops(new EngineHarness(), "{% for i in (1..1000) %}{% for j in (1..1000) %}{% endfor %}{% endfor %}", ProblemCodes.RenderMaxStepsExceeded);
        Assert.That(problem.Message, Does.Contain("100000 steps"));
    }

    [Test]
    public async Task Rule3_huge_output_hits_max_output_size()
    {
        // 6 MB of output in under 100,000 steps.
        const string template = "{% assign s = 'xxxxxxxxxx' %}{% for i in (1..3) %}{% assign s = s | append: s | append: s | append: s | append: s | append: s | append: s | append: s | append: s | append: s %}{% endfor %}{% for i in (1..600) %}{{ s }}{% endfor %}";
        await AssertStops(new EngineHarness(), template, ProblemCodes.RenderMaxOutputExceeded);
    }

    [Test]
    public async Task Rule3_huge_collection_hits_max_collection_size()
    {
        var problem = await AssertStops(new EngineHarness(), "{{ (1..20000) | size }}", ProblemCodes.RenderMaxCollectionExceeded);
        Assert.That(problem.Message, Does.Contain("10000 items"));
    }

    [Test]
    public void Rule3_template_source_over_200_KB_is_refused_at_compile()
    {
        var result = TestEngine.Instance.Compile(new TemplateSource("layouts/t.liquid", new string('x', 200 * 1024 + 1)));

        Assert.That(result.Template, Is.Null);
        Assert.That(result.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("layouts/t.liquid", ProblemCodes.TemplateTooLarge) }));
    }

    [Test]
    public async Task Rule3_a_zero_deadline_stops_the_render_at_once()
    {
        var engine = new EngineHarness(TestEngine.Limits with { Timeout = TimeSpan.Zero });
        await AssertStops(engine, "{% for i in (1..10) %}{{ i }}{% endfor %}", ProblemCodes.RenderTimeout);
    }

    [Test]
    public async Task Rule3_render_past_its_deadline_is_stopped()
    {
        // About 10^12 loop steps with no step limit: no machine finishes that in 100 ms, so only the deadline can stop it.
        var engine = new EngineHarness(TestEngine.Limits with { Timeout = TimeSpan.FromMilliseconds(100), MaxSteps = int.MaxValue });
        const string template = "{% for i in (1..10000) %}{% for j in (1..10000) %}{% for k in (1..10000) %}{% endfor %}{% endfor %}{% endfor %}";

        var problem = await AssertStops(engine, template, ProblemCodes.RenderTimeout);

        Assert.That(problem.Message, Is.EqualTo("The render took longer than 0.1 s and was stopped."));
    }

    [Test]
    public void Rule3_default_limits_are_the_required_values()
    {
        Assert.That(RenderLimits.Default, Is.EqualTo(new RenderLimits
        {
            MaxRecursion = 20, MaxSteps = 100_000, MaxOutputSize = 5_000_000, MaxCollectionSize = 10_000,
            MaxTemplateBytes = 200 * 1024, Timeout = TimeSpan.FromSeconds(2),
        }));
    }

    [Test]
    public void Rule3_caller_cancellation_is_not_reported_as_a_timeout()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.That(() => new EngineHarness().RenderAsync("{{ 1 }}", cancellationToken: cancelled.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    // §6.4 File access: {% render %} sees only the partials in the request, from memory.

    [TestCase("../outside", TestName = "Rule4_render_cannot_leave_the_partials(parent)")]
    [TestCase("../snippets/card", TestName = "Rule4_render_cannot_leave_the_partials(dot dot inside)")]
    [TestCase("theme.json", TestName = "Rule4_render_cannot_leave_the_partials(theme.json)")]
    [TestCase("layouts/home", TestName = "Rule4_render_cannot_leave_the_partials(layout)")]
    public async Task Rule4_render_only_sees_the_given_partials(string name)
    {
        var outside = Path.Combine(TestContext.CurrentContext.WorkDirectory, "outside.liquid");
        File.WriteAllText(outside, "SECRET");
        try
        {
            var engine = new EngineHarness().WithPartial("card", "card");
            var problem = await AssertStops(engine, $"{{% render '{name}' %}}", ProblemCodes.RenderError);
            Assert.That(problem.Message, Does.Contain("no such snippet"));
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Test]
    public async Task Rule4_absolute_paths_are_not_read()
    {
        var outside = Path.Combine(Path.GetTempPath(), $"opervia-outside-{Guid.NewGuid():N}.liquid");
        File.WriteAllText(outside, "SECRET");
        try
        {
            await AssertStops(new EngineHarness(), $"{{% render '{outside.Replace('\\', '/').Replace(".liquid", "")}' %}}", ProblemCodes.RenderError);
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Test]
    public async Task Rule4_given_partials_render()
    {
        var engine = new EngineHarness().WithPartial("card", "[{{ v }}]").WithPartial("components/hero", "hero");
        Assert.That(await engine.RenderHtmlAsync("{% render 'card', v: 1 %}{% render 'components/hero' %}"), Is.EqualTo("[1]hero"));
    }

    [Test]
    public async Task Rule4_partials_come_from_each_request_not_a_shared_cache()
    {
        var first = new EngineHarness().WithPartial("card", "first");
        var second = new EngineHarness().WithPartial("card", "second");

        Assert.That(await first.RenderHtmlAsync("{% render 'card' %}"), Is.EqualTo("first"));
        Assert.That(await second.RenderHtmlAsync("{% render 'card' %}"), Is.EqualTo("second"));
    }

    // §6.5 Model boundary (theme renderer): a dedicated JsonObject, no .NET objects, no shared state between renders.

    [Test]
    public async Task Rule5_templates_cannot_reach_dotnet_objects()
    {
        using var harness = new RenderHarness()
            .With("layouts/t.liquid", "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n[{{ site.Count }}{{ site.GetType }}{{ site.tokens.Options }}{{ records.Options }}{{ records.Root.Options }}{{ site.brand.Parent.Parent.Parent }}]")
            .Allowing(ProblemCodes.TemplateUndeclaredField); // records.Options: not a schema field, on purpose.

        Assert.That(await harness.RenderHtmlAsync(), Is.EqualTo("[]"));
    }

    [Test]
    public async Task Rule5_only_the_dedicated_model_is_reachable_not_the_callers_data()
    {
        // Fluid exposes JsonArray.Parent/Root; they must lead only to the model built for this render.
        using var harness = new RenderHarness()
            .With("layouts/t.liquid", "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n{{ records.Parent }}|{{ records.Root }}")
            .Allowing(ProblemCodes.TemplateUndeclaredField);
        var data = RenderHarness.Inventory();
        data["secret"] = "do-not-render";

        var html = await harness.RenderHtmlAsync(data: data);

        Assert.That(html, Does.Contain("Alpha"));
        Assert.That(html, Does.Not.Contain("do-not-render"));
    }

    [Test]
    public async Task Rule5_rendering_does_not_change_the_input_and_can_repeat()
    {
        using var harness = new RenderHarness();
        var renderer = harness.Compile();
        var site = harness.Site();
        var data = RenderHarness.Inventory();
        var before = data.ToJsonString();

        var first = await renderer.RenderAsync("home", site, data);
        var second = await renderer.RenderAsync("home", site, data);

        Assert.That(second.Html, Is.EqualTo(first.Html));
        Assert.That(data.ToJsonString(), Is.EqualTo(before));
    }

    // §6.6 Token values are validated before theme_styles writes them; "</style" never appears.

    [Test]
    public async Task Rule6_invalid_site_token_never_reaches_css()
    {
        using var harness = new RenderHarness().WithLayout("{% theme_styles %}");
        var theme = harness.Load();
        var resolution = SiteResolver.Resolve(theme, SiteLoader.Parse("""{ "tokens": { "color.primary": "#fff;}<\/style><script>x" } }""").Site!);

        var result = await ThemeRenderer.Compile(theme, TestEngine.Instance).Renderer!.RenderAsync("t", resolution.Site);

        Assert.That(resolution.Problems.Single().Code, Is.EqualTo(ProblemCodes.SiteInvalidTokenValue));
        Assert.That(result.Html, Is.EqualTo("<style>:root{--color-primary:#C8102E;--density:comfortable;}</style>"));
    }

    [TestCase("color.primary", "#fff;}</style><script>x", TestName = "Rule6_host_supplied_token_is_rechecked(markup)")]
    [TestCase("color.primary", "red", TestName = "Rule6_host_supplied_token_is_rechecked(wrong type)")]
    [TestCase("density", "roomy", TestName = "Rule6_host_supplied_token_is_rechecked(not in options)")]
    public async Task Rule6_host_supplied_token_is_rechecked(string token, string value)
    {
        using var harness = new RenderHarness().WithLayout("{% theme_styles %}");
        var site = harness.Site();
        var tampered = site with { Tokens = new Dictionary<string, string>(site.Tokens) { [token] = value } };

        var result = await harness.Compile().RenderAsync("t", tampered);

        Assert.That(result.Html, Is.Null);
        Assert.That(result.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("layouts/t.liquid", ProblemCodes.RenderError) }));
        Assert.That(result.Problems[0].Message, Does.Contain($"Token \"{token}\""));
    }
}
