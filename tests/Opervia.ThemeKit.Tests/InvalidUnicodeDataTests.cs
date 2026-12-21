using System.Net;
using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;
using Opervia.ThemeKit.Tests.Mcp;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// Data whose text isn't valid Unicode: an escaped lone surrogate (<c>"\ud800"</c>) parses as JSON, but can't be read as
/// a .NET string. On a theme with a data schema, checking such data reports it and never throws, and the real CLI, dev
/// server and MCP server still render the records that are fine. A page that outputs the bad value fails with
/// <c>render.error</c> (open question 83).
/// </summary>
public class InvalidUnicodeDataTests
{
    // Raw strings: the files hold the six characters \ud800, as a data feed would send them.
    private const string KeyData = """{ "inventory": [ { "slug": "\ud800", "model": "Broken" }, { "slug": "b", "model": "Valid" } ] }""";
    private const string FieldData = """{ "inventory": [ { "slug": "a", "model": "bad \ud800" }, { "slug": "b", "model": "Valid" } ] }""";

    private TempTheme theme = null!;

    [SetUp]
    public void SetUp()
    {
        theme = new TempTheme()
            .WithManifest()
            .With("layouts/home.liquid", """
                ---
                { "data": { "source": "inventory", "mode": "list" } }
                ---
                <ul>{% for record in records %}<li>{{ record.slug }}: {{ record.model }}</li>{% endfor %}</ul>
                """)
            .With("layouts/vehicle.liquid", """
                ---
                { "data": { "source": "inventory", "mode": "record", "key": "slug" } }
                ---
                <h1>{{ record.model }}</h1>
                """)
            .With("data/inventory.schema.json", """
                { "name": "inventory", "key": "slug",
                  "fields": { "slug": { "type": "text", "required": true }, "model": { "type": "text" } } }
                """)
            .With("samples/key.json", KeyData)
            .With("samples/field.json", FieldData);
    }

    [TearDown]
    public void TearDown() => theme.Dispose();

    private static string Field(string sample) => sample == "key" ? "slug" : "model";

    // DataChecker

    [TestCase("key")]
    [TestCase("field")]
    public void The_checker_reports_text_that_is_not_valid_Unicode_as_the_wrong_type(string sample)
    {
        var check = ThemeCheck.Run(theme.Root);
        var data = DataLoader.Parse(sample == "key" ? KeyData : FieldData).Data!;

        var problems = DataChecker.Check(check.Theme!, data);

        Assert.That(problems.Select(p => (p.Path, p.Code, p.Severity)), Is.EqualTo(new[]
        {
            ($"data.json#inventory[0].{Field(sample)}", ProblemCodes.DataInvalidFieldType, ProblemSeverity.Warning),
        }));
        Assert.That(problems[0].Message, Is.EqualTo("Must be text, found text that isn't valid Unicode (a lone surrogate)."));
    }

    [Test]
    public void The_checker_reports_invalid_Unicode_put_in_a_node_by_code()
    {
        var check = ThemeCheck.Run(theme.Root);
        var data = new JsonObject
        {
            ["inventory"] = new JsonArray(new JsonObject { ["slug"] = "a", ["model"] = "bad " + (char)0xDC00 }),
        };

        var problems = DataChecker.Check(check.Theme!, data);

        Assert.That(problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("data.json#inventory[0].model", ProblemCodes.DataInvalidFieldType) }));
    }

    // CLI

    [TestCase("key")]
    [TestCase("field")]
    public async Task Validate_reports_the_value_and_exits_0(string sample)
    {
        var run = await CliRunner.RunAsync("validate", theme.Root, "--data", Path.Combine(theme.Root, "samples", $"{sample}.json"));

        Assert.That(run.ExitCode, Is.EqualTo(0), run.Stderr);
        Assert.That(run.Stderr, Does.Not.Contain("Unhandled exception"));
        Assert.That(run.Stdout, Does.Contain($"{sample}.json#inventory[0].{Field(sample)}: {ProblemCodes.DataInvalidFieldType}: warning: Must be text, found text that isn't valid Unicode"));
    }

    [TestCase("key")]
    [TestCase("field")]
    public async Task Render_renders_a_valid_record(string sample)
    {
        var run = await CliRunner.RunAsync("render", theme.Root, "--layout", "vehicle", "--key", "b", "--data", Path.Combine(theme.Root, "samples", $"{sample}.json"));

        Assert.That(run.ExitCode, Is.EqualTo(0), run.Stderr);
        Assert.That(run.Stdout, Does.Contain("<h1>Valid</h1>"));
        Assert.That(run.Stderr, Does.Contain(ProblemCodes.DataInvalidFieldType).And.Not.Contain("Unhandled exception"));
    }

    // Dev server

    [TestCase("key")]
    [TestCase("field")]
    public async Task Dev_serves_a_valid_record_and_fails_only_the_pages_that_output_the_value(string sample)
    {
        await using var server = await DevServerProcess.StartAsync(theme.Root, "--data", Path.Combine(theme.Root, "samples", $"{sample}.json"));

        var record = await server.GetAsync("/vehicle/b");
        var list = await server.GetAsync("/");

        Assert.That(record.Status, Is.EqualTo(HttpStatusCode.OK), record.Body);
        Assert.That(record.Body, Does.Contain("<h1>Valid</h1>"));
        Assert.That(list.Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(list.Body, Does.Contain(ProblemCodes.RenderError).And.Not.Contain("The dev server failed"));
    }

    [Test]
    public async Task Dev_fails_the_page_of_a_record_whose_other_value_is_not_valid_Unicode()
    {
        await using var server = await DevServerProcess.StartAsync(theme.Root, "--data", Path.Combine(theme.Root, "samples", "field.json"));

        var page = await server.GetAsync("/vehicle/a");

        Assert.That(page.Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(page.Body, Does.Contain(ProblemCodes.RenderError));
    }

    [Test]
    public async Task Dev_does_not_find_a_record_by_a_key_that_is_not_valid_Unicode()
    {
        // The key matches nothing (decision 0008), and no request can name it: %ED%A0%80 isn't valid UTF-8.
        await using var server = await DevServerProcess.StartAsync(theme.Root, "--data", Path.Combine(theme.Root, "samples", "key.json"));

        var page = await server.GetAsync("/vehicle/%ED%A0%80");

        Assert.That(page.Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    // MCP server

    [TestCase("key")]
    [TestCase("field")]
    public async Task Render_layout_renders_a_valid_record_and_reports_the_value(string sample)
    {
        await using var server = await McpServerProcess.StartAsync(theme.Root);

        var call = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "vehicle", ["key"] = "b", ["data"] = $"samples/{sample}.json" });

        Assert.That(call["isError"]?.GetValue<bool>() ?? false, Is.False, call.ToJsonString());
        var result = call["structuredContent"]!.AsObject();
        Assert.That(result["html"]!.GetValue<string>(), Does.Contain("<h1>Valid</h1>"));
        Assert.That(result["problems"]!.AsArray().Select(p => p!["code"]!.GetValue<string>()), Is.EqualTo(new[] { ProblemCodes.DataInvalidFieldType }));
    }
}
