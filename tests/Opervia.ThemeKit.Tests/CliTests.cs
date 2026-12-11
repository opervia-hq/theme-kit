using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

/// <summary><c>opervia-theme validate</c> and <c>render</c>, run as a process: exit codes, stdout and stderr.</summary>
public class CliTests
{
    private const int Ok = 0, Problems = 1, Usage = 2;

    private static string Fixture => Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "basic-theme");

    private static string Write(TempTheme folder, string name, string content)
    {
        folder.With($"../{Path.GetFileName(folder.Root)}-{name}", content);
        return Path.GetFullPath(Path.Combine(folder.Root, "..", $"{Path.GetFileName(folder.Root)}-{name}"));
    }

    private static string Code(string problemLine) => problemLine.Split(": ")[1];

    // Usage

    [Test]
    public async Task No_arguments_prints_usage_and_exits_2()
    {
        var run = await CliRunner.RunAsync();
        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Usage, "")));
        Assert.That(run.Stderr, Does.StartWith("usage: opervia-theme"));
    }

    [TestCase("help")]
    [TestCase("--help")]
    public async Task Help_prints_usage_and_exits_0(string command)
    {
        var run = await CliRunner.RunAsync(command);
        Assert.That(run.ExitCode, Is.EqualTo(Ok));
        Assert.That(run.Stdout, Does.Contain("validate <theme>").And.Contain("--layout <name>"));
    }

    [TestCase(new[] { "build" }, "unknown command 'build'", TestName = "Usage_error(unknown command)")]
    [TestCase(new[] { "validate" }, "needs a theme folder", TestName = "Usage_error(validate without folder)")]
    [TestCase(new[] { "validate", "a", "b" }, "'validate' takes only a theme folder, got 2: a b", TestName = "Usage_error(validate with two folders)")]
    [TestCase(new[] { "validate", "x", "--layout", "home" }, "unknown option '--layout'", TestName = "Usage_error(option validate doesn't take)")]
    [TestCase(new[] { "render", "x" }, "needs --layout", TestName = "Usage_error(render without layout)")]
    [TestCase(new[] { "render", "x", "--layout" }, "'--layout' needs a value", TestName = "Usage_error(option without value)")]
    [TestCase(new[] { "render", "x", "--layout", "a", "--layout", "b" }, "more than once", TestName = "Usage_error(option twice)")]
    [TestCase(new[] { "render", "x", "--layout", "home", "--watch", "y" }, "unknown option '--watch'", TestName = "Usage_error(unknown option)")]
    [TestCase(new[] { "validate", "does-not-exist" }, "theme folder not found", TestName = "Usage_error(missing folder)")]
    public async Task Usage_error(string[] args, string message)
    {
        var run = await CliRunner.RunAsync(args);

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Usage, "")));
        Assert.That(run.StderrLines[0], Does.StartWith("opervia-theme: ").And.Contain(message));
    }

    // validate

    [Test]
    public async Task Validate_valid_theme_exits_0_and_prints_no_problems()
    {
        var run = await CliRunner.RunAsync("validate", Fixture);

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Ok, "")));
        Assert.That(run.Stderr, Does.Contain("no problems"));
    }

    [Test]
    public async Task Validate_reports_problems_from_load_validate_and_compile_one_per_line()
    {
        using var harness = new RenderHarness()
            .With("components/banner/banner.liquid", "<b></b>")
            .With("components/banner/banner.schema.json", "{")                                   // load: theme.invalid_json
            .With("theme.json", RenderHarness.Manifest.Replace("\"#C8102E\"", "\"red\""))         // validate: token.invalid_default
            .With("snippets/card.liquid", "{% if %}");                                            // compile: template.parse_error

        var run = await CliRunner.RunAsync("validate", harness.Theme.Root);

        Assert.That(run.ExitCode, Is.EqualTo(Problems));
        Assert.That(run.StdoutLines.Select(Code), Is.EquivalentTo(new[] { ProblemCodes.ThemeInvalidJson, ProblemCodes.TokenInvalidDefault, ProblemCodes.TemplateParseError }));
        Assert.That(run.StdoutLines, Does.Contain("snippets/card.liquid:1: template.parse_error: Invalid 'if' tag (column 6)"));
        Assert.That(run.Stderr, Does.Contain("3 errors, 0 warnings"));
    }

    [Test]
    public async Task Validate_with_only_warnings_prints_them_and_exits_0()
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", "<a href=\"{{ record.link }}\">");

        var run = await CliRunner.RunAsync("validate", harness.Theme.Root);

        Assert.That(run.ExitCode, Is.EqualTo(Ok));
        Assert.That(run.StdoutLines, Is.EqualTo(new[] { "snippets/card.liquid:1: template.unsafe_url: warning: href=\"{{ record.link }}\" lets data choose the URL's scheme, e.g. javascript:. End the output with | safe_url." }));
        Assert.That(run.Stderr, Does.Contain("0 errors, 1 warning"));
    }

    // render

    [Test]
    public async Task Render_with_only_theme_warnings_prints_them_and_exits_0()
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", "<a href=\"{{ record.slug }}\">{{ record.model }}</a>");
        var data = Write(harness.Theme, "data.json", RenderHarness.Inventory().ToJsonString());

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "home", "--data", data);

        Assert.That(run.ExitCode, Is.EqualTo(Ok));
        Assert.That(run.Stdout, Does.Contain("<a href=\"a\">Alpha</a>"));
        Assert.That(run.StderrLines.Select(Code), Is.EqualTo(new[] { ProblemCodes.TemplateUnsafeUrl }));
    }

    [Test]
    public async Task Render_writes_html_to_stdout()
    {
        using var folder = new TempTheme();
        var site = Write(folder, "site.json", """
            { "brand": { "logo": { "url": "/assets/logo.png", "alt": "Example Motors", "width": 160, "height": 40 } },
              "sections": { "hero": { "variant": "full-bleed", "fields": { "headline": "Spring sale" } } } }
            """);
        var data = Write(folder, "data.json", """{ "inventory": [ { "slug": "s", "year": 2024, "make": "Example", "model": "SUV", "price": 32990 } ] }""");

        var run = await CliRunner.RunAsync("render", Fixture, "--layout", "home", "--site", site, "--data", data);

        Assert.That((run.ExitCode, run.Stderr), Is.EqualTo((Ok, "")));
        Assert.That(run.Stdout, Does.StartWith("<style>:root{").And.Contain("hero--full-bleed").And.Contain("<h1>Spring sale</h1>").And.Contain("<p>$32,990</p>"));
    }

    [Test]
    public async Task Render_out_writes_the_file_and_nothing_to_stdout()
    {
        using var harness = new RenderHarness();
        var outFile = Path.Combine(harness.Theme.Root, "..", $"{Guid.NewGuid():N}.html");
        try
        {
            var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "vehicle", "--key", "a", "--data", Write(harness.Theme, "data.json", RenderHarness.Inventory().ToJsonString()), "--out", outFile);

            Assert.That((run.ExitCode, run.Stdout, run.Stderr), Is.EqualTo((Ok, "", "")));
            Assert.That(File.ReadAllText(outFile), Is.EqualTo("<h2>Alpha $32,990</h2>"));
        }
        finally
        {
            File.Delete(outFile);
        }
    }

    [TestCase(new[] { "--layout", "nope" }, "no layout \"nope\" (layouts: home, vehicle)", TestName = "Render_not_found_is_a_usage_error(layout)")]
    [TestCase(new[] { "--layout", "vehicle", "--key", "zzz", "--data", "DATA" }, "No \"inventory\" record has slug \"zzz\"", TestName = "Render_not_found_is_a_usage_error(record)")]
    [TestCase(new[] { "--layout", "home", "--site", "missing.json" }, "--site: file not found", TestName = "Render_not_found_is_a_usage_error(site file)")]
    public async Task Render_not_found_is_a_usage_error(string[] options, string message)
    {
        using var harness = new RenderHarness();
        var data = Write(harness.Theme, "data.json", RenderHarness.Inventory().ToJsonString());

        var run = await CliRunner.RunAsync(["render", harness.Theme.Root, .. options.Select(o => o == "DATA" ? data : o)]);

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Usage, "")));
        Assert.That(run.StderrLines[0], Does.Contain(message));
    }

    [TestCase("snippets/card.liquid", "{% if %}", ProblemCodes.TemplateParseError, TestName = "Render_of_an_invalid_theme_prints_its_problems_and_no_html(template)")]
    [TestCase("theme.json", "RED-TOKEN", ProblemCodes.TokenInvalidDefault, TestName = "Render_of_an_invalid_theme_prints_its_problems_and_no_html(theme.json only)")]
    public async Task Render_of_an_invalid_theme_prints_its_problems_and_no_html(string file, string content, string code)
    {
        using var harness = new RenderHarness().With(file, content == "RED-TOKEN" ? RenderHarness.Manifest.Replace("\"#C8102E\"", "\"red\"") : content);

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "home");

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Problems, "")));
        Assert.That(run.StderrLines.Select(Code), Is.EqualTo(new[] { code }));
    }

    [Test]
    public async Task Render_with_site_problems_still_renders_and_exits_1()
    {
        using var harness = new RenderHarness().WithLayout("{% theme_styles %}");
        var site = Write(harness.Theme, "site.json", """{ "tokens": { "color.primary": "red" } }""");

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "t", "--site", site);

        Assert.That(run.ExitCode, Is.EqualTo(Problems));
        Assert.That(run.Stdout, Is.EqualTo("<style>:root{--color-primary:#C8102E;--density:comfortable;}</style>"));
        Assert.That(run.StderrLines, Has.Length.EqualTo(1));
        Assert.That(run.StderrLines[0], Does.StartWith($"{Path.GetFileName(site)}: {ProblemCodes.SiteInvalidTokenValue}: "));
    }

    private const string NavSchema = """
        { "name": "hero", "variants": ["split"],
          "fields": { "nav": { "type": "list", "maxItems": 2, "item": { "label": { "type": "text" }, "link": { "type": "link" } },
                               "default": [ { "label": "Inventory", "link": "/listing" } ] } } }
        """;

    private const string NavTemplate = """{% for item in fields.nav %}<a href="{{ item.link | safe_url }}">{{ item.label }}</a>{% endfor %}""";

    [Test]
    public async Task Render_resolves_site_values_keyed_by_a_section_id()
    {
        using var harness = new RenderHarness().WithLayout("{% section 'hero' %}|{% section 'hero', id: 'home-top' %}");
        var site = Write(harness.Theme, "site.json", """{ "sections": { "home-top": { "fields": { "headline": "Top" } } } }""");

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "t", "--site", site);

        Assert.That(run.ExitCode, Is.EqualTo(0), run.Stderr);
        Assert.That(run.Stdout, Is.EqualTo("""<h1 class="split">Theme headline</h1><a>Browse</a>|<h1 class="split">Top</h1><a>Browse</a>"""));
    }

    [Test]
    public async Task Render_with_a_list_too_long_warns_and_exits_0()
    {
        using var harness = new RenderHarness()
            .With("components/hero/hero.schema.json", NavSchema)
            .With("components/hero/hero.liquid", NavTemplate)
            .WithLayout("{% section \"hero\" %}");
        var site = Write(harness.Theme, "site.json", """{ "sections": { "hero": { "fields": { "nav": [ { "label": "A", "link": "/a" }, { "label": "B" }, { "label": "C" } ] } } } }""");

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "t", "--site", site);

        Assert.That(run.ExitCode, Is.EqualTo(0), run.Stderr);
        Assert.That(run.Stdout, Is.EqualTo("""<a href="/a">A</a><a href="">B</a>"""));
        Assert.That(run.StderrLines, Has.Length.EqualTo(1));
        Assert.That(run.StderrLines[0], Does.StartWith($"{Path.GetFileName(site)}: {ProblemCodes.SiteListTooLong}: warning: sections.hero.fields.nav: 3 items"));
    }

    [Test]
    public async Task Render_with_an_invalid_list_uses_the_theme_list_and_exits_1()
    {
        using var harness = new RenderHarness()
            .With("components/hero/hero.schema.json", NavSchema)
            .With("components/hero/hero.liquid", NavTemplate)
            .WithLayout("{% section \"hero\" %}");
        var site = Write(harness.Theme, "site.json", """{ "sections": { "hero": { "fields": { "nav": "Inventory" } } } }""");

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "t", "--site", site);

        Assert.That(run.ExitCode, Is.EqualTo(Problems));
        Assert.That(run.Stdout, Is.EqualTo("""<a href="/listing">Inventory</a>"""));
        Assert.That(run.StderrLines[0], Does.StartWith($"{Path.GetFileName(site)}: {ProblemCodes.SiteInvalidList}: "));
    }

    [TestCase("--site", """{ "tokens": [ }""", ProblemCodes.SiteInvalidJson, TestName = "Render_with_unreadable_input_exits_1(site)")]
    [TestCase("--data", """{ "inventory": [ }""", ProblemCodes.DataInvalidJson, TestName = "Render_with_unreadable_input_exits_1(data)")]
    [TestCase("--data", """[ 1, 2 ]""", ProblemCodes.DataInvalidJson, TestName = "Render_with_unreadable_input_exits_1(data not an object)")]
    public async Task Render_with_unreadable_input_exits_1(string option, string json, string code)
    {
        using var harness = new RenderHarness();

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "home", option, Write(harness.Theme, "input.json", json));

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Problems, "")));
        Assert.That(run.StderrLines.Select(Code), Is.EqualTo(new[] { code }));
    }

    [Test]
    public async Task Render_failure_prints_the_render_problem_and_no_html()
    {
        using var harness = new RenderHarness().WithLayout("{% for i in (1..1000) %}{% for j in (1..1000) %}{% endfor %}{% endfor %}");

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "t");

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Problems, "")));
        Assert.That(run.StderrLines, Is.EqualTo(new[] { "layouts/t.liquid: render.max_steps_exceeded: The render exceeded the limit of 100000 steps." }));
    }

    [Test]
    public async Task Render_url_sets_site_url_and_absolute_url()
    {
        using var harness = new RenderHarness().WithLayout("<link rel=\"canonical\" href=\"{{ '/inventory' | absolute_url }}\">{{ site.url }}");

        var withUrl = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "t", "--url", "https://www.example.com");
        var without = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "t");

        Assert.That((withUrl.ExitCode, withUrl.Stderr), Is.EqualTo((Ok, "")));
        Assert.That(withUrl.Stdout, Is.EqualTo("<link rel=\"canonical\" href=\"https://www.example.com/inventory\">https://www.example.com"));
        Assert.That(without.Stdout, Is.EqualTo("<link rel=\"canonical\" href=\"/inventory\">"));
    }

    [Test]
    public async Task Render_url_that_is_not_an_origin_is_a_render_error()
    {
        using var harness = new RenderHarness().WithLayout("{{ site.url }}");

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "t", "--url", "https://www.example.com/shop");

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Problems, "")));
        Assert.That(run.StderrLines.Select(Code), Is.EqualTo(new[] { ProblemCodes.RenderError }));
        Assert.That(run.StderrLines[0], Does.StartWith("layouts/t.liquid: render.error: The site URL \"https://www.example.com/shop\""));
    }

    [Test]
    public async Task Help_lists_the_url_option()
    {
        var run = await CliRunner.RunAsync("help");
        Assert.That(run.Stdout, Does.Contain("--url <origin>"));
    }

    [Test]
    public async Task Render_comparing_a_text_price_with_a_number_is_a_render_error_not_a_crash()
    {
        using var harness = new RenderHarness().With("layouts/home.liquid", """
            ---
            { "data": { "source": "inventory", "mode": "list" } }
            ---
            {% for v in records %}{% if v.price > 0 %}{{ v.model }}{% endif %}{% endfor %}
            """);
        var data = Write(harness.Theme, "data.json", """{ "inventory": [ { "slug": "a", "model": "Alpha", "price": "15990" } ] }""");

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "home", "--data", data);

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Problems, "")));
        Assert.That(run.StderrLines, Has.Length.EqualTo(2));
        Assert.That(run.StderrLines[0], Does.EndWith("data.json#inventory[0].price: data.invalid_field_type: warning: Must be a number, found text (\"15990\")."), "the schema says price is a number");
        Assert.That(run.StderrLines[1], Is.EqualTo("layouts/home.liquid: render.error: comparison of String with Integer failed"));
    }
}
