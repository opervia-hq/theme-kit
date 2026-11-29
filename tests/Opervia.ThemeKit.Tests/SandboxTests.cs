using System.Diagnostics;
using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>AGENTS.md §6: every sandbox and safety rule has a test here, grouped by rule number.</summary>
public class SandboxTests
{
    private const string Script = "<script>alert(1)</script>";
    private const string Escaped = "&lt;script&gt;alert(1)&lt;/script&gt;";

    private static JsonObject DataWith(string value) =>
        new() { ["inventory"] = new JsonArray(new JsonObject { ["slug"] = "a", ["model"] = value, ["price"] = 1 }) };

    // §6.1 Encode all output.

    [Test]
    public async Task Rule1_script_in_record_data_renders_escaped()
    {
        using var harness = new RenderHarness();

        var html = await harness.RenderAsync("home", data: DataWith(Script));

        Assert.That(html, Does.Contain(Escaped));
        Assert.That(html, Does.Not.Contain("<script"));
    }

    [Test]
    public async Task Rule1_script_in_site_values_renders_escaped()
    {
        using var harness = new RenderHarness().WithLayout("{{ site.brand.tagline }}{% section 'hero' %}");

        var html = await harness.RenderAsync(siteJson: $$"""
            { "brand": { "tagline": "{{Script.Replace("/", "\\/")}}" },
              "sections": { "hero": { "fields": { "headline": "{{Script.Replace("/", "\\/")}}" } } } }
            """);

        Assert.That(html, Does.Not.Contain("<script"));
        Assert.That(html.Split(Escaped).Length - 1, Is.EqualTo(2));
    }

    // §6.2 Neutralize raw.

    [Test]
    public async Task Rule2_raw_filter_does_not_bypass_encoding()
    {
        using var harness = new RenderHarness().WithLayout("{% for r in records %}{{ r.model | raw }}{% endfor %}")
            .With("layouts/t.liquid", "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n{% for r in records %}{{ r.model | raw }}{% endfor %}");

        Assert.That(await harness.RenderAsync(data: DataWith(Script)), Is.EqualTo(Escaped));
    }

    // §6.3 Limits. Each must fail fast with a clear RenderException, never hang.

    private static async Task<RenderException> AssertStops(RenderHarness harness, RenderLimits? limits = null)
    {
        var watch = Stopwatch.StartNew();
        var exception = await Task.Run(async () =>
        {
            try
            {
                await harness.RenderAsync(limits: limits);
                return null;
            }
            catch (RenderException ex)
            {
                return ex;
            }
        });

        Assert.That(exception, Is.Not.Null, "the render should have been stopped");
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)), "a stopped render must not hang");
        return exception!;
    }

    [Test]
    public async Task Rule3_snippet_that_renders_itself_hits_max_recursion()
    {
        using var harness = new RenderHarness().With("snippets/loop.liquid", "{% render 'loop' %}").WithLayout("{% render 'loop' %}");
        Assert.That((await AssertStops(harness)).Message, Does.Contain("recursion"));
    }

    [TestCase(15, true, TestName = "Rule3_max_recursion_is_20(15 levels render)")]
    [TestCase(25, false, TestName = "Rule3_max_recursion_is_20(25 levels stop)")]
    public async Task Rule3_max_recursion_is_20(int depth, bool renders)
    {
        using var harness = new RenderHarness()
            .With("snippets/nest.liquid", $"{{% if level < {depth} %}}{{% assign next = level | plus: 1 %}}{{% render 'nest', level: next %}}{{% else %}}deep{{% endif %}}")
            .WithLayout("{% render 'nest', level: 1 %}");

        if (renders)
        {
            Assert.That(await harness.RenderAsync(), Is.EqualTo("deep"));
        }
        else
        {
            Assert.That((await AssertStops(harness)).Message, Does.Contain("recursion"));
        }
    }

    [Test]
    public async Task Rule3_component_that_renders_its_own_section_hits_max_recursion()
    {
        using var harness = new RenderHarness().With("components/hero/hero.liquid", "x{% section 'hero' %}").WithLayout("{% section 'hero' %}");
        Assert.That((await AssertStops(harness)).Message, Does.Contain("recursion"));
    }

    [Test]
    public async Task Rule3_nested_loops_hit_max_steps()
    {
        using var harness = new RenderHarness().WithLayout("{% for i in (1..1000) %}{% for j in (1..1000) %}{% endfor %}{% endfor %}");
        Assert.That((await AssertStops(harness)).Message, Does.Contain("100000 steps"));
    }

    [Test]
    public async Task Rule3_huge_output_hits_max_output_size()
    {
        // 6 MB of output in under 100,000 steps.
        using var harness = new RenderHarness().WithLayout("{% assign s = 'xxxxxxxxxx' %}{% for i in (1..3) %}{% assign s = s | append: s | append: s | append: s | append: s | append: s | append: s | append: s | append: s | append: s %}{% endfor %}{% for i in (1..600) %}{{ s }}{% endfor %}");
        Assert.That((await AssertStops(harness)).Message, Does.Contain("output size"));
    }

    [Test]
    public async Task Rule3_huge_collection_hits_max_collection_size()
    {
        using var harness = new RenderHarness().WithLayout("{{ (1..20000) | size }}");
        Assert.That((await AssertStops(harness)).Message, Does.Contain("collection size"));
    }

    [Test]
    public void Rule3_template_source_over_200_KB_is_refused_at_compile()
    {
        using var harness = new RenderHarness().WithLayout(new string('x', 200 * 1024 + 1));

        var result = ThemeRenderer.Compile(harness.Load());

        Assert.That(result.Renderer, Is.Null);
        Assert.That(result.Problems.Single().Code, Is.EqualTo(ProblemCodes.TemplateTooLarge));
    }

    [Test]
    public async Task Rule3_render_past_its_deadline_is_stopped()
    {
        using var harness = new RenderHarness().WithLayout("{% for i in (1..10) %}{{ i }}{% endfor %}");
        var stopped = await AssertStops(harness, RenderLimits.Default with { Timeout = TimeSpan.Zero });
        Assert.That(stopped.Message, Does.Contain("took longer than"));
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
        using var harness = new RenderHarness().WithLayout("{% for i in (1..10) %}{{ i }}{% endfor %}");
        var renderer = harness.Compile();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.That(() => renderer.RenderAsync("t", harness.Site(), cancellationToken: cancelled.Token), Throws.InstanceOf<OperationCanceledException>());
    }

    // §6.4 File access: only this theme's snippets and component templates, from memory.

    [TestCase("../outside", TestName = "Rule4_render_cannot_leave_the_theme(parent)")]
    [TestCase("../snippets/card", TestName = "Rule4_render_cannot_leave_the_theme(dot dot inside)")]
    [TestCase("theme.json", TestName = "Rule4_render_cannot_read_theme_files(theme.json)")]
    [TestCase("layouts/home", TestName = "Rule4_render_cannot_read_theme_files(layout)")]
    public async Task Rule4_render_only_sees_snippets_and_components(string name)
    {
        using var harness = new RenderHarness().WithLayout($"{{% render '{name}' %}}");
        File.WriteAllText(Path.Combine(harness.Theme.Root, "..", "outside.liquid"), "SECRET");
        try
        {
            Assert.That((await AssertStops(harness)).Message, Does.Contain("is not a snippet"));
        }
        finally
        {
            File.Delete(Path.Combine(harness.Theme.Root, "..", "outside.liquid"));
        }
    }

    [Test]
    public async Task Rule4_absolute_paths_are_not_read()
    {
        var outside = Path.Combine(Path.GetTempPath(), $"opervia-outside-{Guid.NewGuid():N}.liquid");
        File.WriteAllText(outside, "SECRET");
        try
        {
            using var harness = new RenderHarness().WithLayout($"{{% render '{outside.Replace('\\', '/').Replace(".liquid", "")}' %}}");
            Assert.That((await AssertStops(harness)).Message, Does.Contain("is not a snippet"));
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Test]
    public async Task Rule4_snippets_are_read_from_memory_not_disk()
    {
        using var harness = new RenderHarness().WithLayout("{% render 'card', record: records[0] %}{% render 'later' %}");
        var renderer = harness.Compile();
        harness.With("snippets/later.liquid", "ADDED AFTER COMPILE");

        Assert.That(() => renderer.RenderAsync("t", harness.Site(), RenderHarness.Inventory()), Throws.TypeOf<RenderException>().With.Message.Contains("is not a snippet"));
    }

    [Test]
    public async Task Rule4_snippets_and_components_can_be_rendered()
    {
        using var harness = new RenderHarness().WithLayout("{% render 'card', record: r %}{% render 'components/hero' %}");
        Assert.That(await harness.RenderAsync(), Is.EqualTo("<p>|</p><h1 class=\"\"></h1><a></a>"));
    }

    // §6.5 Model boundary: a dedicated JsonObject, no .NET members, no shared state between renders.

    [Test]
    public async Task Rule5_templates_cannot_reach_dotnet_objects()
    {
        using var harness = new RenderHarness()
            .With("layouts/t.liquid", "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n[{{ site.Count }}{{ site.GetType }}{{ site.tokens.Options }}{{ records.Options }}{{ records.Root.Options }}{{ site.brand.Parent.Parent.Parent }}]");

        Assert.That(await harness.RenderAsync(), Is.EqualTo("[]"));
    }

    [Test]
    public async Task Rule5_only_the_dedicated_model_is_reachable_not_the_callers_data()
    {
        // Fluid exposes JsonArray.Parent/Root; they must lead only to the model built for this render.
        using var harness = new RenderHarness()
            .With("layouts/t.liquid", "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n{{ records.Parent }}|{{ records.Root }}");
        var data = RenderHarness.Inventory();
        data["secret"] = "do-not-render";

        var html = await harness.RenderAsync(data: data);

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

        Assert.That(second, Is.EqualTo(first));
        Assert.That(data.ToJsonString(), Is.EqualTo(before));
    }

    // §6.6 Token values are validated before theme_styles writes them; "</style" never appears.

    [Test]
    public async Task Rule6_invalid_site_token_never_reaches_css()
    {
        using var harness = new RenderHarness().WithLayout("{% theme_styles %}");
        var theme = harness.Load();
        var resolution = SiteResolver.Resolve(theme, SiteLoader.Parse("""{ "tokens": { "color.primary": "#fff;}<\/style><script>x" } }""").Site!);

        var html = await ThemeRenderer.Compile(theme).Renderer!.RenderAsync("t", resolution.Site);

        Assert.That(resolution.Problems.Single().Code, Is.EqualTo(ProblemCodes.SiteInvalidTokenValue));
        Assert.That(html, Is.EqualTo("<style>:root{--color-primary:#C8102E;--density:comfortable;}</style>"));
    }

    [TestCase("color.primary", "#fff;}</style><script>x", TestName = "Rule6_host_supplied_token_is_rechecked(markup)")]
    [TestCase("color.primary", "red", TestName = "Rule6_host_supplied_token_is_rechecked(wrong type)")]
    [TestCase("density", "roomy", TestName = "Rule6_host_supplied_token_is_rechecked(not in options)")]
    public void Rule6_host_supplied_token_is_rechecked(string token, string value)
    {
        using var harness = new RenderHarness().WithLayout("{% theme_styles %}");
        var site = harness.Site();
        var tampered = site with { Tokens = new Dictionary<string, string>(site.Tokens) { [token] = value } };

        Assert.That(() => harness.Compile().RenderAsync("t", tampered), Throws.TypeOf<RenderException>().With.Message.Contains($"Token \"{token}\""));
    }
}
