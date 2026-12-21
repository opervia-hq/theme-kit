using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;
using Opervia.ThemeKit.Tests.Mcp;

namespace Opervia.ThemeKit.Tests;

/// <summary>The record key rule (decision 0006): the record's key, written as text, equals the requested key exactly.</summary>
public class RecordKeyTests
{
    /// <summary>One record whose <c>slug</c> is <paramref name="keyJson"/>, written as raw JSON.</summary>
    private static JsonObject OneRecord(string keyJson) =>
        JsonNode.Parse($$"""{ "inventory": [ { "slug": {{keyJson}}, "model": "Found" } ] }""")!.AsObject();

    private static async Task<bool> FindsAsync(string keyJson, string requested)
    {
        using var harness = new RenderHarness();
        try
        {
            var result = await harness.RenderAsync("vehicle", data: OneRecord(keyJson), recordKey: requested);
            return result.Html?.Contains("Found") == true;
        }
        catch (RenderNotFoundException)
        {
            return false;
        }
    }

    [TestCase("\"2024-example-suv\"", "2024-example-suv")]
    [TestCase("\"42\"", "42")]
    [TestCase("42", "42")]
    [TestCase("42.0", "42")]
    [TestCase("4.2e1", "42")]
    [TestCase("4200E-2", "42")]
    [TestCase("0.5", "0.5")]
    [TestCase("5e-1", "0.5")]
    [TestCase("-3", "-3")]
    [TestCase("-0", "0")]
    [TestCase("1000000", "1000000")]
    [TestCase("1e6", "1000000")]
    [TestCase("4.50", "4.5")]
    [TestCase("0.000001", "0.000001")]
    [TestCase("true", "true")]
    [TestCase("false", "false")]
    [TestCase("1234567890123456789012345678", "1234567890123456789012345678")]
    public async Task Matches(string keyJson, string requested) =>
        Assert.That(await FindsAsync(keyJson, requested), Is.True);

    [TestCase("\"\\ud800\"", TestName = "Text_is_null_for_invalid_UTF16(a lone high surrogate, parsed)")]
    [TestCase("\"\\udc00\"", TestName = "Text_is_null_for_invalid_UTF16(a lone low surrogate, parsed)")]
    [TestCase("\"a\\ud800b\"", TestName = "Text_is_null_for_invalid_UTF16(a lone surrogate between letters, parsed)")]
    [TestCase("\"\\udc00\\ud800\"", TestName = "Text_is_null_for_invalid_UTF16(a pair in the wrong order, parsed)")]
    public void Text_is_null_for_invalid_UTF16(string keyJson) =>
        Assert.That(RecordKey.Text(JsonNode.Parse(keyJson)), Is.Null);

    // Built at run time: attribute arguments are stored as UTF-8, which turns a lone surrogate into U+FFFD.
    [TestCase("", 0xD800, "", TestName = "Text_is_null_for_invalid_UTF16_built_in_code(a lone high surrogate)")]
    [TestCase("x", 0xDC00, "", TestName = "Text_is_null_for_invalid_UTF16_built_in_code(a lone low surrogate at the end)")]
    [TestCase("a", 0xD800, "b", TestName = "Text_is_null_for_invalid_UTF16_built_in_code(a lone high surrogate between letters)")]
    public void Text_is_null_for_invalid_UTF16_built_in_code(string before, int surrogate, string after)
    {
        var key = before + (char)surrogate + after;

        Assert.That(RecordKey.Text(JsonValue.Create(key)), Is.Null);
    }

    [Test]
    public void Text_keeps_a_valid_surrogate_pair()
    {
        Assert.That(RecordKey.Text(JsonNode.Parse("\"car \\ud83d\\ude97\"")), Is.EqualTo("car 🚗"));
        Assert.That(RecordKey.Text(JsonValue.Create("car 🚗")), Is.EqualTo("car 🚗"));
    }

    [TestCase("42.0", "42.0", TestName = "Does_not_match(the number as written)")]
    [TestCase("4.2e1", "4.2e1", TestName = "Does_not_match(an exponent)")]
    [TestCase("42", "+42", TestName = "Does_not_match(a plus sign)")]
    [TestCase("42", "042", TestName = "Does_not_match(a leading zero)")]
    [TestCase("\"042\"", "42", TestName = "Does_not_match(a string is compared as it is)")]
    [TestCase("\"Slug\"", "slug", TestName = "Does_not_match(case)")]
    [TestCase("true", "True", TestName = "Does_not_match(boolean case)")]
    [TestCase("null", "null", TestName = "Does_not_match(null)")]
    [TestCase("{}", "{}", TestName = "Does_not_match(an object)")]
    [TestCase("[42]", "42", TestName = "Does_not_match(an array)")]
    [TestCase("1e300", "1" + "000", TestName = "Does_not_match(too many digits before the point)")]
    [TestCase("1e-30", "0", TestName = "Does_not_match(too many digits after the point, not rounded to zero)")]
    [TestCase("12345678901234567890123456789", "12345678901234567890123456789", TestName = "Does_not_match(29 digits)")]
    public async Task Does_not_match(string keyJson, string requested) =>
        Assert.That(await FindsAsync(keyJson, requested), Is.False);

    [Test]
    public async Task A_record_without_the_key_never_matches()
    {
        using var harness = new RenderHarness();
        var data = JsonNode.Parse("""{ "inventory": [ { "model": "No key" }, { "slug": 7, "model": "Found" } ] }""")!.AsObject();

        Assert.That(await harness.RenderHtmlAsync("vehicle", data: data, recordKey: "7"), Does.Contain("Found"));
    }

    [Test]
    public async Task The_first_match_in_list_order_wins()
    {
        using var harness = new RenderHarness();
        var data = JsonNode.Parse("""{ "inventory": [ { "slug": 42.0, "model": "First" }, { "slug": "42", "model": "Second" } ] }""")!.AsObject();

        Assert.That(await harness.RenderHtmlAsync("vehicle", data: data, recordKey: "42"), Does.Contain("First"));
    }

    [Test]
    public async Task A_number_a_host_puts_in_the_model_follows_the_same_rule()
    {
        using var harness = new RenderHarness();
        var data = new JsonObject { ["inventory"] = new JsonArray(new JsonObject { ["slug"] = 4.5, ["model"] = "Double" }, new JsonObject { ["slug"] = 1e21, ["model"] = "Huge" }) };

        Assert.That(await harness.RenderHtmlAsync("vehicle", data: data, recordKey: "4.5"), Does.Contain("Double"));
        Assert.That(await harness.RenderHtmlAsync("vehicle", data: data, recordKey: "1000000000000000000000"), Does.Contain("Huge"), ".NET writes this double as 1E+21; its plain form has 22 digits");
    }

    // Every front door: render --key, dev and render_layout use the same rule.

    private static TempTheme NumericTheme(out string data)
    {
        var theme = new TempTheme()
            .With("theme.json", """{ "formatVersion": 1, "name": "keys", "version": "1.0.0" }""")
            .With("layouts/item.liquid", "---\n{ \"data\": { \"source\": \"items\", \"mode\": \"record\", \"key\": \"id\" } }\n---\n<p>{{ record.title }}</p>");
        data = Path.Combine(theme.Root, "data.json");
        File.WriteAllText(data, """{ "items": [ { "id": 42.0, "title": "Forty-two" } ] }""");
        return theme;
    }

    [Test]
    public async Task Render_key_uses_the_rule()
    {
        using var theme = NumericTheme(out var data);

        var found = await CliRunner.RunAsync("render", theme.Root, "--layout", "item", "--data", data, "--key", "42");
        var asWritten = await CliRunner.RunAsync("render", theme.Root, "--layout", "item", "--data", data, "--key", "42.0");

        Assert.That((found.ExitCode, found.Stdout), Is.EqualTo((0, "<p>Forty-two</p>")), found.Stderr);
        Assert.That(asWritten.ExitCode, Is.EqualTo(2), "a record that doesn't exist is a usage error");
    }

    [Test]
    public async Task Dev_uses_the_rule()
    {
        using var theme = NumericTheme(out _);
        await using var server = await DevServerProcess.StartAsync(theme.Root);

        var found = await server.GetAsync("/item/42");
        var asWritten = await server.GetAsync("/item/42.0");

        Assert.That(((int)found.Status, found.Body.Contains("Forty-two")), Is.EqualTo((200, true)), found.Body);
        Assert.That((int)asWritten.Status, Is.EqualTo(404));
    }

    [Test]
    public async Task Render_layout_uses_the_rule()
    {
        using var theme = NumericTheme(out _);
        await using var server = await McpServerProcess.StartAsync(theme.Root);

        var found = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "item", ["key"] = "42" });
        var asWritten = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "item", ["key"] = "42.0" });

        Assert.That(found["structuredContent"]!["html"]!.GetValue<string>(), Is.EqualTo("<p>Forty-two</p>"));
        Assert.That(asWritten["isError"]!.GetValue<bool>(), Is.True);
    }
}
