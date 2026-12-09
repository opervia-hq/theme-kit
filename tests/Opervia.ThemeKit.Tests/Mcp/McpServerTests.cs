using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Tests.Mcp;

/// <summary><c>opervia-theme-mcp</c> (slice 10), driven over stdio like any MCP client.</summary>
public class McpServerTests
{
    private static readonly string RepoRoot = typeof(McpServerTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "RepoRoot").Value!;

    private static readonly string[] ToolNames = ["validate_theme", "render_layout", "explain_problem", "describe_format", "scaffold_component", "scaffold_schema"];

    private TempTheme folder = null!;
    private string theme = null!;
    private string secret = null!;

    [SetUp]
    public void SetUp()
    {
        // <temp>/theme is the starter; <temp>/outside.json sits next to it, outside the theme folder.
        folder = new TempTheme();
        theme = Path.Combine(folder.Root, "theme");
        var starter = Path.Combine(RepoRoot, "templates", "starter");
        foreach (var file in Directory.EnumerateFiles(starter, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(theme, Path.GetRelativePath(starter, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        secret = Path.Combine(folder.Root, "outside.json");
        File.WriteAllText(secret, """{ "inventory": [ { "slug": "SECRET" } ], "tokens": { "color.primary": "#000000" } }""");
    }

    [TearDown]
    public void TearDown() => folder.Dispose();

    // Protocol

    [Test]
    public async Task Initialize_names_the_server_and_offers_tools()
    {
        await using var server = await McpServerProcess.StartAsync(theme);

        Assert.That(server.InitializeResult["protocolVersion"]!.GetValue<string>(), Is.EqualTo(McpServerProcess.ProtocolVersion));
        Assert.That(server.InitializeResult["serverInfo"]!["name"]!.GetValue<string>(), Is.EqualTo("opervia-theme"));
        Assert.That(server.InitializeResult["capabilities"]!["tools"], Is.Not.Null);
        Assert.That(server.InitializeResult["instructions"]!.GetValue<string>(), Does.Contain(Path.GetFullPath(theme)));
    }

    [Test]
    public async Task Lists_exactly_the_six_tools_with_descriptions_and_schemas()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var tools = (await server.RequestAsync("tools/list"))["tools"]!.AsArray().Select(t => t!.AsObject()).ToList();

        Assert.That(tools.Select(t => t["name"]!.GetValue<string>()), Is.EquivalentTo(ToolNames));
        foreach (var tool in tools)
        {
            Assert.That(tool["description"]!.GetValue<string>(), Is.Not.Empty);
            Assert.That(tool["inputSchema"]!["type"]!.GetValue<string>(), Is.EqualTo("object"));
            Assert.That(tool["annotations"]!["openWorldHint"]!.GetValue<bool>(), Is.False, "no tool reaches outside the theme folder");
            Assert.That(tool["annotations"]!["destructiveHint"]!.GetValue<bool>(), Is.False);
        }

        var readOnly = tools.Where(t => t["annotations"]!["readOnlyHint"]!.GetValue<bool>()).Select(t => t["name"]!.GetValue<string>());
        Assert.That(readOnly, Is.EquivalentTo(ToolNames.Except(["scaffold_component", "scaffold_schema"])));

        var render = tools.Single(t => t["name"]!.GetValue<string>() == "render_layout");
        Assert.That(render["inputSchema"]!["required"]!.AsArray().Select(r => r!.GetValue<string>()), Is.EqualTo(new[] { "layout" }));
        var schema = tools.Single(t => t["name"]!.GetValue<string>() == "scaffold_schema");
        Assert.That(schema["inputSchema"]!["required"]!.AsArray().Select(r => r!.GetValue<string>()), Is.EquivalentTo(new[] { "list", "sample" }));
    }

    [Test]
    public async Task Standard_output_carries_only_protocol_messages()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        await server.CallToolAsync("validate_theme");
        await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home" });
        await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "nope" });

        Assert.That(server.StrayOutput, Is.Empty);
    }

    [Test]
    public async Task Without_a_theme_folder_it_prints_usage_and_exits_2()
    {
        var (exit, stdout, stderr) = await McpServerProcess.RunAsync();

        Assert.That(exit, Is.EqualTo(2));
        Assert.That(stdout, Is.Empty);
        Assert.That(stderr, Does.Contain("usage: opervia-theme-mcp <theme-folder | package.optheme>"));
    }

    [Test]
    public async Task A_missing_theme_folder_exits_2()
    {
        var (exit, stdout, stderr) = await McpServerProcess.RunAsync(Path.Combine(folder.Root, "nope"));

        Assert.That(exit, Is.EqualTo(2));
        Assert.That(stdout, Is.Empty);
        Assert.That(stderr, Does.Contain("theme folder not found"));
    }

    // validate_theme

    [Test]
    public async Task Validate_theme_reports_the_starter_valid()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = Structured(await server.CallToolAsync("validate_theme"));

        Assert.That(result["valid"]!.GetValue<bool>(), Is.True);
        Assert.That(result["errors"]!.GetValue<int>(), Is.Zero);
        Assert.That(result["problems"]!.AsArray(), Is.Empty);
    }

    [Test]
    public async Task Validate_theme_reports_every_problem_with_path_code_and_severity()
    {
        File.WriteAllText(Path.Combine(theme, "snippets", "head.liquid"), "{% if %}");
        var hero = Path.Combine(theme, "components", "hero", "hero.liquid");
        File.AppendAllText(hero, "<a href=\"{{ fields.cta_link }}\">x</a>");
        var unsafeLine = File.ReadAllText(hero).Split('\n').Length;     // the appended line is the last one
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = Structured(await server.CallToolAsync("validate_theme"));
        var problems = result["problems"]!.AsArray().Select(p => p!.AsObject()).ToList();

        Assert.That(result["valid"]!.GetValue<bool>(), Is.False);
        Assert.That(result["errors"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(result["warnings"]!.GetValue<int>(), Is.EqualTo(1));
        var parse = problems.Single(p => p["code"]!.GetValue<string>() == "template.parse_error");
        Assert.That(parse["path"]!.GetValue<string>(), Is.EqualTo("snippets/head.liquid:1"));
        Assert.That(parse["severity"]!.GetValue<string>(), Is.EqualTo("error"));
        var warning = problems.Single(p => p["code"]!.GetValue<string>() == "template.unsafe_url");
        Assert.That(warning["severity"]!.GetValue<string>(), Is.EqualTo("warning"));
        Assert.That(warning["text"]!.GetValue<string>(), Does.StartWith($"components/hero/hero.liquid:{unsafeLine}: template.unsafe_url: warning: "));
    }

    // render_layout

    [Test]
    public async Task Render_layout_uses_the_theme_folders_site_and_data_by_default()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home" }));

        Assert.That(result["html"]!.GetValue<string>(), Does.Contain("Spring sale").And.Contain("2024 Example SUV"));
        Assert.That(result["problems"]!.AsArray(), Is.Empty);
    }

    [Test]
    public async Task Render_layout_renders_a_record()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "vehicle", ["key"] = "2023-example-sedan" }));

        Assert.That(result["html"]!.GetValue<string>(), Does.Contain("<h1>2023 Example Sedan</h1>"));
    }

    [Test]
    public async Task The_text_copy_of_a_result_is_readable_json()
    {
        // Clients that ignore structuredContent read the text block; HTML in it must not be <-escaped.
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "vehicle", ["key"] = "2023-example-sedan" });

        var text = Text(result);
        Assert.That(text, Does.Contain("<h1>2023 Example Sedan</h1>").And.Not.Contain("\\u003C"));
        Assert.That(JsonNode.Parse(text)!["html"]!.GetValue<string>(), Is.EqualTo(Structured(result)["html"]!.GetValue<string>()));
    }

    [TestCase('/')]
    [TestCase('\\', Description = "a backslash is a separator on every OS")]
    public async Task Render_layout_takes_site_and_data_files_inside_the_theme(char separator)
    {
        Directory.CreateDirectory(Path.Combine(theme, "samples"));
        File.WriteAllText(Path.Combine(theme, "samples", "site.json"), """{ "brand": { "logo": { "url": "/assets/logo.svg", "alt": "x" } }, "sections": { "hero": { "fields": { "headline": "Autumn deals" } } } }""");
        File.WriteAllText(Path.Combine(theme, "samples", "data.json"), """{ "inventory": [ { "slug": "a", "year": 2020, "make": "Example", "model": "Coupe", "price": 1 } ] }""");
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home", ["site"] = $"samples{separator}site.json", ["data"] = $"samples{separator}data.json" }));

        Assert.That(result["html"]!.GetValue<string>(), Does.Contain("Autumn deals").And.Contain("2020 Example Coupe").And.Not.Contain("Spring sale"));
    }

    [Test]
    public async Task Render_layout_reports_site_problems_and_still_renders()
    {
        File.WriteAllText(Path.Combine(theme, "site.json"), """{ "sections": { "hero": { "fields": { "cta_link": "javascript:alert(1)" } } } }""");
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home" }));
        var codes = result["problems"]!.AsArray().Select(p => p!["code"]!.GetValue<string>());

        Assert.That(codes, Is.EquivalentTo(new[] { "site.missing_brand", "site.invalid_link" }));
        Assert.That(result["html"]!.GetValue<string>(), Does.Contain("Find your next car").And.Not.Contain("javascript:"));
    }

    [Test]
    public async Task Render_layout_resolves_site_values_keyed_by_a_section_id()
    {
        File.WriteAllText(Path.Combine(theme, "layouts", "home.liquid"), "{% section 'hero', id: 'home-top' %}");
        File.WriteAllText(Path.Combine(theme, "site.json"), """
            { "brand": { "logo": { "url": "/assets/logo.svg", "alt": "Example Motors" } },
              "sections": { "home-top": { "fields": { "headline": "Top of home" } } } }
            """);
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home" }));

        Assert.That(result["problems"]!.AsArray(), Is.Empty);
        Assert.That(result["html"]!.GetValue<string>(), Does.Contain("<h1>Top of home</h1>"));
    }

    [Test]
    public async Task Render_layout_returns_no_html_when_the_theme_has_errors()
    {
        File.WriteAllText(Path.Combine(theme, "snippets", "head.liquid"), "{% if %}");
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home" }));

        AssertHtmlIsExplicitlyNull(result);
        Assert.That(result["problems"]!.AsArray().Select(p => p!["code"]!.GetValue<string>()), Does.Contain("template.parse_error"));
    }

    [Test]
    public async Task Render_layout_returns_no_html_when_the_data_file_is_unreadable()
    {
        File.WriteAllText(Path.Combine(theme, "broken.json"), """{"inventory": [1,}""");
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home", ["data"] = "broken.json" }));

        AssertHtmlIsExplicitlyNull(result);
        var problem = result["problems"]!.AsArray().Single()!;
        Assert.That(problem["code"]!.GetValue<string>(), Is.EqualTo("data.invalid_json"));
        Assert.That(problem["path"]!.GetValue<string>(), Does.StartWith("broken.json"));
    }

    [Test]
    public async Task Render_layout_url_sets_site_url_and_absolute_url()
    {
        File.WriteAllText(Path.Combine(theme, "layouts", "canonical.liquid"), "[{{ site.url }}][{{ '/inventory' | absolute_url }}]");
        await using var server = await McpServerProcess.StartAsync(theme);

        var withUrl = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "canonical", ["url"] = "https://www.example.com" }));
        var without = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "canonical" }));

        Assert.That(withUrl["html"]!.GetValue<string>(), Is.EqualTo("[https://www.example.com][https://www.example.com/inventory]"));
        Assert.That(without["html"]!.GetValue<string>(), Is.EqualTo("[][/inventory]"));
    }

    [Test]
    public async Task Render_layout_url_that_is_not_an_origin_is_a_render_problem()
    {
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home", ["url"] = "javascript:alert(1)" }));

        AssertHtmlIsExplicitlyNull(result);
        var problem = result["problems"]!.AsArray().Single()!;
        Assert.That((problem["path"]!.GetValue<string>(), problem["code"]!.GetValue<string>()), Is.EqualTo(("layouts/home.liquid", "render.error")));
    }

    [Test]
    public async Task Render_layout_url_is_an_optional_string_input()
    {
        await using var server = await McpServerProcess.StartAsync(theme);

        var tools = (await server.RequestAsync("tools/list"))["tools"]!.AsArray();
        var input = tools.Single(t => t!["name"]!.GetValue<string>() == "render_layout")!["inputSchema"]!;

        Assert.That(input["properties"]!["url"]!["description"]!.GetValue<string>(), Does.Contain("origin"));
        Assert.That(input["required"]!.AsArray().Select(r => r!.GetValue<string>()), Is.EqualTo(new[] { "layout" }));
    }

    [Test]
    public async Task Render_layout_reports_a_liquid_error_as_a_problem_with_no_html()
    {
        File.WriteAllText(Path.Combine(theme, "data.json"), """{ "inventory": [ { "slug": "x", "year": 2025, "make": "Example", "model": "Wagon", "price": "15990", "mileage": 2 } ] }""");
        File.WriteAllText(Path.Combine(theme, "snippets", "vehicle-card.liquid"), "{% if record.price > 0 %}{{ record.model }}{% endif %}");
        await using var server = await McpServerProcess.StartAsync(theme);
        var schema = await OutputSchemaOfAsync(server, "render_layout");

        // Structured() also asserts this is a result, not a tool error.
        var result = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home" }));

        AssertHtmlIsExplicitlyNull(result);
        var problems = result["problems"]!.AsArray();
        Assert.That(problems.Select(p => (p!["path"]!.GetValue<string>(), p["code"]!.GetValue<string>())).First(), Is.EqualTo(("data.json#inventory[0].price", "data.invalid_field_type")), "the starter's schema says price is a number");
        var problem = problems.Single(p => p!["code"]!.GetValue<string>() == "render.error")!;
        Assert.That(problem["path"]!.GetValue<string>(), Is.EqualTo("layouts/home.liquid"));
        Assert.That(problem["code"]!.GetValue<string>(), Is.EqualTo("render.error"));
        Assert.That(problem["message"]!.GetValue<string>(), Is.EqualTo("comparison of String with Integer failed"));
        Assert.That(OutputSchema.Violations(schema, result), Is.Empty);
    }

    private static IEnumerable<TestCaseData> RenderOutcomes()
    {
        yield return new TestCaseData("success", null, null).SetArgDisplayNames("success");
        yield return new TestCaseData("theme error", "snippets/head.liquid", "{% if %}").SetArgDisplayNames("theme error");
        yield return new TestCaseData("unreadable data", "data.json", """{"inventory": [1,}""").SetArgDisplayNames("unreadable data");
    }

    [TestCaseSource(nameof(RenderOutcomes))]
    public async Task Render_layout_results_match_the_advertised_output_schema(string outcome, string? file, string? content)
    {
        if (file is not null)
        {
            File.WriteAllText(Path.Combine(theme, file), content);
        }

        await using var server = await McpServerProcess.StartAsync(theme);
        var schema = await OutputSchemaOfAsync(server, "render_layout");
        var result = Structured(await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home" }));

        Assert.That(schema["required"]!.AsArray().Select(r => r!.GetValue<string>()), Does.Contain("html"), "the schema the bug broke against");
        Assert.That(result["html"] is null, Is.EqualTo(outcome != "success"), "a failed render has no HTML");
        Assert.That(OutputSchema.Violations(schema, result), Is.Empty, outcome);
    }

    [Test]
    public async Task Every_tool_result_matches_its_advertised_output_schema()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var calls = new (string Tool, JsonObject Arguments)[]
        {
            ("validate_theme", []),
            ("render_layout", new JsonObject { ["layout"] = "vehicle", ["key"] = "2024-example-suv" }),
            ("explain_problem", new JsonObject { ["code"] = "template.unsafe_url" }),
            ("scaffold_component", new JsonObject { ["name"] = "promo" }),
            ("scaffold_schema", new JsonObject { ["list"] = "people", ["sample"] = "people.json" }),
        };
        File.WriteAllText(Path.Combine(theme, "people.json"), """{ "people": [ { "name": "Ada", "born": "1815-12-10", "tags": null } ] }""");

        foreach (var (tool, arguments) in calls)
        {
            var schema = await OutputSchemaOfAsync(server, tool);
            var result = Structured(await server.CallToolAsync(tool, arguments));
            Assert.That(OutputSchema.Violations(schema, result), Is.Empty, tool);
        }
    }

    [Test]
    public void The_schema_check_reports_a_missing_required_property()
    {
        // Guards the tests above: the exact failure clients reported.
        var schema = JsonNode.Parse("""{ "type": "object", "properties": { "html": { "type": ["string", "null"] } }, "required": ["html"] }""")!;

        Assert.That(OutputSchema.Violations(schema, new JsonObject()), Is.EqualTo(new[] { "$: missing required property \"html\"" }));
        Assert.That(OutputSchema.Violations(schema, new JsonObject { ["html"] = null }), Is.Empty);
        Assert.That(OutputSchema.Violations(schema, new JsonObject { ["html"] = 1 }), Has.One.Contains("expected string or null"));
    }

    private static void AssertHtmlIsExplicitlyNull(JsonObject result)
    {
        Assert.That(result.ContainsKey("html"), Is.True, "\"html\" must be present, as null, not left out");
        Assert.That(result["html"], Is.Null, "a failed render has no HTML");
    }

    private static async Task<JsonObject> OutputSchemaOfAsync(McpServerProcess server, string tool)
    {
        var tools = (await server.RequestAsync("tools/list"))["tools"]!.AsArray();
        return tools.Single(t => t!["name"]!.GetValue<string>() == tool)!["outputSchema"]!.AsObject();
    }

    [Test]
    public async Task Render_layout_of_an_unknown_layout_is_a_tool_error_listing_the_layouts()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "nope" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("no layout \"nope\"").And.Contain("home, vehicle"));
    }

    // Paths outside the theme folder (AGENTS.md §8, slice 10: "a test proves paths outside the theme folder are refused")

    private static IEnumerable<TestCaseData> OutsidePaths()
    {
        foreach (var argument in new[] { "site", "data" })
        {
            yield return new TestCaseData(argument, "../outside.json").SetArgDisplayNames(argument, "parent");
            yield return new TestCaseData(argument, "layouts/../../outside.json").SetArgDisplayNames(argument, "down then out");

            // A backslash is a separator on every OS, so these are refused on Linux and macOS too, not "not found".
            yield return new TestCaseData(argument, "..\\outside.json").SetArgDisplayNames(argument, "parent, backslash");
            yield return new TestCaseData(argument, "a\\..\\..\\outside.json").SetArgDisplayNames(argument, "missing folder then out, backslash");
            yield return new TestCaseData(argument, "assets\\..\\..\\outside.json").SetArgDisplayNames(argument, "real folder then out, backslash");
            yield return new TestCaseData(argument, "layouts/..\\..\\outside.json").SetArgDisplayNames(argument, "mixed separators");
            yield return new TestCaseData(argument, "\\outside.json").SetArgDisplayNames(argument, "rooted, backslash");
            yield return new TestCaseData(argument, "C:\\outside.json").SetArgDisplayNames(argument, "drive");
            yield return new TestCaseData(argument, "C:outside.json").SetArgDisplayNames(argument, "drive-relative");
            yield return new TestCaseData(argument, "ABSOLUTE").SetArgDisplayNames(argument, "absolute");
            yield return new TestCaseData(argument, "/outside.json").SetArgDisplayNames(argument, "rooted");
            yield return new TestCaseData(argument, "").SetArgDisplayNames(argument, "empty");
        }
    }

    [TestCaseSource(nameof(OutsidePaths))]
    public async Task Paths_outside_the_theme_folder_are_refused(string argument, string path)
    {
        path = path == "ABSOLUTE" ? secret : path;
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "vehicle", ["key"] = "SECRET", [argument] = path });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("was refused"));
        Assert.That(result.ToJsonString(), Does.Not.Contain("#000000").And.Not.Contain("<h1>"), "nothing was read from the outside file or rendered");
    }

    [Test]
    public async Task Absolute_paths_are_refused_even_inside_the_theme()
    {
        // The rule is "relative to the theme folder", not just "ends up inside it".
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home", ["site"] = Path.Combine(theme, "site.json") });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("must be relative to the theme folder"));
    }

    [Test]
    public async Task Paths_with_a_NUL_character_are_refused()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home", ["data"] = "data.json\0.txt" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("NUL character"));
    }

    [Test]
    public async Task Paths_through_a_link_are_refused_even_when_the_link_is_inside()
    {
        var outside = Path.Combine(folder.Root, "outside");
        Directory.CreateDirectory(outside);
        File.Copy(secret, Path.Combine(outside, "data.json"));
        var link = Path.Combine(theme, "linked");
        await CreateDirectoryLinkAsync(link, outside);

        try
        {
            await using var server = await McpServerProcess.StartAsync(theme);
            var result = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "vehicle", ["key"] = "SECRET", ["data"] = "linked/data.json" });

            Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(result), Does.Contain("link"));
            Assert.That(result.ToJsonString(), Does.Not.Contain("<h1>"));
        }
        finally
        {
            Directory.Delete(link); // The link only, not its target.
        }
    }

    [Test]
    public async Task A_missing_file_inside_the_theme_is_a_tool_error()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home", ["site"] = "missing.json" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("site file not found: missing.json"));
    }

    // explain_problem and describe_format

    [TestCase("template.unsafe_url", "warning", "Layouts and templates")]
    [TestCase("site.invalid_link", "error", "Site values")]
    [TestCase("site.list_too_long", "warning", "Site values")]
    [TestCase("site.unknown_field", "warning", "Site values")]
    [TestCase("defaults.unknown_field", "warning", "Theme defaults")]
    [TestCase("component.nested_list", "error", "Components")]
    [TestCase("component.missing_item", "error", "Components")]
    [TestCase("component.invalid_max_items", "error", "Components")]
    [TestCase("site.invalid_list", "error", "Site values")]
    [TestCase("token.invalid_font_option", "error", "Tokens")]
    [TestCase("token.missing_font_file", "error", "Tokens")]
    [TestCase("layout.invalid_section_id", "error", "Layouts and templates")]
    [TestCase("layout.reserved_section_argument", "error", "Layouts and templates")]
    [TestCase("render.max_collection_exceeded", "error", "Render")]
    public async Task Explain_problem_returns_the_spec_entry(string code, string severity, string category)
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = Structured(await server.CallToolAsync("explain_problem", new JsonObject { ["code"] = code }));

        Assert.That(result["code"]!.GetValue<string>(), Is.EqualTo(code));
        Assert.That(result["severity"]!.GetValue<string>(), Is.EqualTo(severity));
        Assert.That(result["category"]!.GetValue<string>(), Is.EqualTo(category));
        Assert.That(result["raisedWhen"]!.GetValue<string>(), Is.Not.Empty.And.Not.StartWith("**"));
        Assert.That(result["path"]!.GetValue<string>(), Is.Not.Empty);
    }

    [Test]
    public async Task Explain_problem_of_an_unknown_code_lists_the_codes()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = await server.CallToolAsync("explain_problem", new JsonObject { ["code"] = "nope.nope" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("theme.missing_manifest").And.Contain("render.error"));
    }

    [Test]
    public async Task Describe_format_returns_the_specification()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = await server.CallToolAsync("describe_format");

        var spec = File.ReadAllText(Path.Combine(RepoRoot, "spec", "theme-format.md")).Replace("\r\n", "\n");
        Assert.That(Text(result), Is.EqualTo(spec));
    }

    // scaffold_component

    [Test]
    public async Task Scaffold_component_creates_a_component_that_validates_cleanly()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = Structured(await server.CallToolAsync("scaffold_component", new JsonObject { ["name"] = "promo-banner", ["variants"] = new JsonArray("wide", "narrow") }));

        Assert.That(result["created"]!.AsArray().Select(p => p!.GetValue<string>()),
            Is.EqualTo(new[] { "components/promo-banner/promo-banner.liquid", "components/promo-banner/promo-banner.schema.json" }));
        Assert.That(File.Exists(Path.Combine(theme, "components", "promo-banner", "promo-banner.schema.json")), Is.True);

        var check = Structured(await server.CallToolAsync("validate_theme"));
        Assert.That(check["problems"]!.AsArray(), Is.Empty, "no errors and no warnings");
    }

    [Test]
    public async Task Scaffold_component_never_overwrites()
    {
        var template = Path.Combine(theme, "components", "hero", "hero.liquid");
        var before = File.ReadAllText(template);
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = await server.CallToolAsync("scaffold_component", new JsonObject { ["name"] = "hero" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("already exists"));
        Assert.That(File.ReadAllText(template), Is.EqualTo(before));
    }

    [TestCase("../evil")]
    [TestCase("..\\evil")]
    [TestCase("a/b")]
    [TestCase("Evil")]
    [TestCase("")]
    [TestCase("C:evil")]
    public async Task Scaffold_component_refuses_names_that_are_not_plain_names(string name)
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = await server.CallToolAsync("scaffold_component", new JsonObject { ["name"] = name });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("not a valid component name"));
        Assert.That(Directory.EnumerateFileSystemEntries(folder.Root).Select(Path.GetFileName), Is.EquivalentTo(new[] { "theme", "outside.json" }), "nothing written next to the theme");
        Assert.That(Directory.EnumerateDirectories(Path.Combine(theme, "components")).Select(Path.GetFileName), Is.EquivalentTo(new[] { "hero", "site-nav" }));
    }

    [Test]
    public async Task Scaffold_component_refuses_a_linked_components_folder()
    {
        var outside = Path.Combine(folder.Root, "outside");
        Directory.CreateDirectory(outside);
        var components = Path.Combine(theme, "components");
        Directory.Move(components, Path.Combine(folder.Root, "components-moved"));
        await CreateDirectoryLinkAsync(components, outside);

        try
        {
            await using var server = await McpServerProcess.StartAsync(theme);
            var result = await server.CallToolAsync("scaffold_component", new JsonObject { ["name"] = "promo" });

            Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
            Assert.That(Text(result), Does.Contain("link"));
            Assert.That(Directory.EnumerateFileSystemEntries(outside), Is.Empty, "nothing written through the link");
        }
        finally
        {
            Directory.Delete(components);
        }
    }

    // scaffold_schema

    [Test]
    public async Task Scaffold_schema_creates_a_schema_that_validates_cleanly()
    {
        // The starter ships a schema for inventory; without it, the scaffolded one must cover every field its templates read.
        File.Delete(Path.Combine(theme, "data", "inventory.schema.json"));
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = Structured(await server.CallToolAsync("scaffold_schema", new JsonObject { ["list"] = "inventory", ["sample"] = "data.json" }));

        Assert.That(result["created"]!.GetValue<string>(), Is.EqualTo("data/inventory.schema.json"));
        Assert.That(result["notes"]!.AsArray(), Is.Empty);
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(theme, "data", "inventory.schema.json")))!;
        Assert.That(schema["fields"]!["price"]!["type"]!.GetValue<string>(), Is.EqualTo("number"));
        Assert.That(schema["fields"]!["slug"]!["type"]!.GetValue<string>(), Is.EqualTo("text"));

        var check = Structured(await server.CallToolAsync("validate_theme"));
        Assert.That(check["problems"]!.AsArray(), Is.Empty, "no errors and no warnings, sample data included");
    }

    [Test]
    public async Task Scaffold_schema_returns_notes_on_what_it_could_not_infer()
    {
        File.WriteAllText(Path.Combine(theme, "dev-sample.json"), """{ "people": [ { "name": "Ada", "age": 36 }, { "name": "Alan", "age": "41" } ] }""");
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = Structured(await server.CallToolAsync("scaffold_schema", new JsonObject { ["list"] = "people", ["sample"] = "dev-sample.json" }));

        Assert.That(result["notes"]!.AsArray().Select(n => n!.GetValue<string>()), Has.One.StartsWith("age: the sample mixes number and text"));
    }

    [Test]
    public async Task Scaffold_schema_never_overwrites()
    {
        var existing = Path.Combine(theme, "data", "inventory.schema.json");
        var before = File.ReadAllText(existing);
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = await server.CallToolAsync("scaffold_schema", new JsonObject { ["list"] = "inventory", ["sample"] = "data.json" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("already exists"));
        Assert.That(File.ReadAllText(existing), Is.EqualTo(before));
    }

    [TestCase("../evil")]
    [TestCase("..\\evil")]
    [TestCase("a/b")]
    [TestCase("")]
    [TestCase("C:evil")]
    [TestCase(".hidden")]
    public async Task Scaffold_schema_refuses_list_names_that_are_not_plain_names(string list)
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = await server.CallToolAsync("scaffold_schema", new JsonObject { ["list"] = list, ["sample"] = "data.json" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("can't be scaffolded"));
        Assert.That(Directory.EnumerateFileSystemEntries(folder.Root).Select(Path.GetFileName), Is.EquivalentTo(new[] { "theme", "outside.json" }), "nothing written next to the theme");
        Assert.That(Directory.EnumerateFiles(Path.Combine(theme, "data")).Select(Path.GetFileName), Is.EqualTo(new[] { "inventory.schema.json" }));
    }

    [TestCase("../outside.json")]
    [TestCase("ABSOLUTE")]
    public async Task Scaffold_schema_refuses_a_sample_outside_the_theme_folder(string sample)
    {
        sample = sample == "ABSOLUTE" ? secret : sample;
        await using var server = await McpServerProcess.StartAsync(theme);

        var result = await server.CallToolAsync("scaffold_schema", new JsonObject { ["list"] = "people", ["sample"] = sample });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("was refused"));
        Assert.That(File.Exists(Path.Combine(theme, "data", "people.schema.json")), Is.False);
    }

    [Test]
    public async Task Scaffold_schema_of_a_list_the_sample_does_not_have_names_its_lists()
    {
        await using var server = await McpServerProcess.StartAsync(theme);
        var result = await server.CallToolAsync("scaffold_schema", new JsonObject { ["list"] = "people", ["sample"] = "data.json" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(Text(result), Does.Contain("no list \"people\"").And.Contain("\"inventory\""));
        Assert.That(File.Exists(Path.Combine(theme, "data", "people.schema.json")), Is.False);
    }

    // No network, no command execution

    [Test]
    public void The_server_assembly_references_no_network_or_process_api()
    {
        using var stream = File.OpenRead(McpServerProcess.McpPath);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        var references = metadata.AssemblyReferences.Select(h => metadata.GetString(metadata.GetAssemblyReference(h).Name)).ToList();

        Assert.That(references, Does.Contain("Opervia.ThemeKit.Format").And.Contain("ModelContextProtocol.Core"), "the test reads the right assembly");
        Assert.That(references, Has.None.StartsWith("System.Net").And.None.EqualTo("System.Diagnostics.Process").And.None.EqualTo("Opervia.ThemeKit.Cli"));
    }

    private static JsonObject Structured(JsonObject callResult)
    {
        Assert.That(callResult["isError"]?.GetValue<bool>() ?? false, Is.False, $"tool error: {Text(callResult)}");
        return callResult["structuredContent"]!.AsObject();
    }

    private static string Text(JsonObject callResult) =>
        string.Concat(callResult["content"]!.AsArray().Select(c => c!["text"]?.GetValue<string>()));

    private static async Task CreateDirectoryLinkAsync(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            // A junction needs no special rights on Windows, unlike a symbolic link.
            var start = new System.Diagnostics.ProcessStartInfo("cmd") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "/c", "mklink", "/J", link, target }) start.ArgumentList.Add(arg);
            using var process = System.Diagnostics.Process.Start(start)!;
            await process.WaitForExitAsync();
            Assert.That(process.ExitCode, Is.Zero, "creating the junction");
        }
        else
        {
            Directory.CreateSymbolicLink(link, target);
        }

        Assert.That(new DirectoryInfo(link).LinkTarget, Is.Not.Null, "the test needs a real link");
    }
}
