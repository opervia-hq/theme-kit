using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Tests.Mcp;

namespace Opervia.ThemeKit.Tests;

/// <summary>Sample data checked against data schemas (decision 0006): warnings with full paths, in every front door.</summary>
public class DataCheckerTests
{
    private const string Schema = """
        {
          "name": "properties",
          "key": "slug",
          "fields": {
            "slug":     { "type": "text", "required": true },
            "title":    { "type": "text", "maxLength": 5 },
            "status":   { "type": "choice", "options": ["for-sale", "sold"] },
            "price":    { "type": "number" },
            "featured": { "type": "boolean" },
            "website":  { "type": "link" },
            "accent":   { "type": "color" },
            "listed":   { "type": "date" },
            "notes":    { "type": "markdown" },
            "photo":    { "type": "image" },
            "address":  { "type": "object", "fields": { "city": { "type": "text", "required": true } } },
            "photos":   { "type": "list", "item": { "type": "image" } },
            "rooms":    { "type": "list", "item": { "type": "object", "fields": { "name": { "type": "text", "required": true }, "size": { "type": "number" } } } }
          }
        }
        """;

    private static TempTheme Theme() => new TempTheme()
        .With("theme.json", """{ "formatVersion": 1, "name": "t", "version": "0.1.0" }""")
        .With("layouts/home.liquid", "---\n{ \"data\": { \"source\": \"properties\", \"mode\": \"list\" } }\n---\n<p>{{ records.size }}</p>")
        .With("data/properties.schema.json", Schema);

    private static Theme Loaded(TempTheme theme) => ThemeLoader.Load(theme.Root).Theme!;

    /// <summary>The problems for one record, given as the JSON of its properties after a valid <c>slug</c>.</summary>
    private static (string Path, string Code)[] Check(string recordProperties)
    {
        using var theme = Theme();
        var data = JsonNode.Parse($$"""{ "properties": [ { "slug": "a"{{(recordProperties.Length > 0 ? ", " + recordProperties : "")}} } ] }""")!.AsObject();
        var problems = DataChecker.Check(Loaded(theme), data);
        Assert.That(problems.Select(p => p.Severity), Has.All.EqualTo(ProblemSeverity.Warning));
        return problems.Select(p => (p.Path, p.Code)).ToArray();
    }

    private static (string, string) At(string field, string code) => ($"data.json#properties[0].{field}", code);

    [Test]
    public void A_record_that_fits_has_no_problems()
    {
        var record = """
            "title": "Flat", "status": "sold", "price": 250000.5, "featured": false, "website": "https://example.com/a",
            "accent": "#1D4ED8", "listed": "2026-12-07", "notes": "**Bright**", "photo": { "url": "/a.jpg", "alt": "Front", "width": 800, "height": 600 },
            "address": { "city": "Example City" }, "photos": [ { "url": "/b.jpg" } ], "rooms": [ { "name": "Kitchen", "size": 12 } ]
            """;

        Assert.That(Check(record), Is.Empty);
    }

    [Test]
    public void Optional_fields_may_be_missing_or_null() => Assert.That(Check("\"price\": null"), Is.Empty);

    [TestCase("\"slug\": null", TestName = "Missing_field(null)")]
    public void Missing_field(string _)
    {
        using var theme = Theme();
        var data = JsonNode.Parse("""{ "properties": [ { "title": "x" }, { "slug": null } ] }""")!.AsObject();

        Assert.That(DataChecker.Check(Loaded(theme), data).Select(p => (p.Path, p.Code)), Is.EqualTo(new[]
        {
            ("data.json#properties[0].slug", ProblemCodes.DataMissingField),
            ("data.json#properties[1].slug", ProblemCodes.DataMissingField),
        }));
    }

    [Test]
    public void Required_fields_inside_objects_and_list_items_are_checked() =>
        Assert.That(Check("\"address\": {}, \"rooms\": [ { \"size\": 3 } ]"), Is.EqualTo(new[]
        {
            At("address.city", ProblemCodes.DataMissingField),
            At("rooms[0].name", ProblemCodes.DataMissingField),
        }));

    [Test]
    public void Unknown_fields_are_reported_at_every_level() =>
        Assert.That(Check("\"bedrooms\": 3, \"address\": { \"city\": \"X\", \"zip\": \"1\" }, \"rooms\": [ { \"name\": \"A\", \"floor\": 1 } ]"), Is.EqualTo(new[]
        {
            At("address.zip", ProblemCodes.DataUnknownField),
            At("rooms[0].floor", ProblemCodes.DataUnknownField),
            At("bedrooms", ProblemCodes.DataUnknownField),
        }));

    [TestCase("\"title\": 5", "title", TestName = "Invalid_field_type(text given a number)")]
    [TestCase("\"title\": \"Longer\"", "title", TestName = "Invalid_field_type(text over maxLength)")]
    [TestCase("\"status\": \"rented\"", "status", TestName = "Invalid_field_type(choice not in options)")]
    [TestCase("\"price\": \"15990\"", "price", TestName = "Invalid_field_type(number given text)")]
    [TestCase("\"featured\": \"yes\"", "featured", TestName = "Invalid_field_type(boolean given text)")]
    [TestCase("\"website\": \"javascript:alert(1)\"", "website", TestName = "Invalid_field_type(unsafe link)")]
    [TestCase("\"accent\": \"blue\"", "accent", TestName = "Invalid_field_type(named color)")]
    [TestCase("\"listed\": \"07/12/2026\"", "listed", TestName = "Invalid_field_type(date not ISO 8601)")]
    [TestCase("\"listed\": \"2026-02-30\"", "listed", TestName = "Invalid_field_type(date that doesn't exist)")]
    [TestCase("\"listed\": \"2026-12-07T25:00\"", "listed", TestName = "Invalid_field_type(hour 25)")]
    [TestCase("\"notes\": [\"a\"]", "notes", TestName = "Invalid_field_type(markdown given a list)")]
    [TestCase("\"photo\": \"/a.jpg\"", "photo", TestName = "Invalid_field_type(image given a string)")]
    [TestCase("\"photo\": { \"alt\": \"No url\" }", "photo", TestName = "Invalid_field_type(image without url)")]
    [TestCase("\"photo\": { \"url\": \"data:image/png;base64,AA\" }", "photo", TestName = "Invalid_field_type(image with unsafe url)")]
    [TestCase("\"photo\": { \"url\": \"/a.jpg\", \"width\": \"800\" }", "photo", TestName = "Invalid_field_type(image width as text)")]
    [TestCase("\"address\": \"1 Main St\"", "address", TestName = "Invalid_field_type(object given text)")]
    [TestCase("\"photos\": { \"url\": \"/a.jpg\" }", "photos", TestName = "Invalid_field_type(list given an object)")]
    [TestCase("\"photos\": [ { \"url\": \"/a.jpg\" }, \"/b.jpg\" ]", "photos[1]", TestName = "Invalid_field_type(list item of the wrong type)")]
    [TestCase("\"photos\": [ null ]", "photos[0]", TestName = "Invalid_field_type(null list item)")]
    public void Invalid_field_type(string property, string field) =>
        Assert.That(Check(property), Is.EqualTo(new[] { At(field, ProblemCodes.DataInvalidFieldType) }));

    [TestCase("2026-12-07")]
    [TestCase("2026-12-07T09:30")]
    [TestCase("2026-12-07T09:30:15Z")]
    [TestCase("2026-12-07T09:30:15.250+01:00")]
    public void Iso_dates_and_date_times_are_accepted(string date) =>
        Assert.That(Check($"\"listed\": \"{date}\""), Is.Empty);

    [Test]
    public void MaxLength_counts_characters_not_bytes() =>
        Assert.That(Check("\"title\": \"Ćafé🏠\""), Is.Empty, "five characters, more UTF-16 units and bytes");

    [Test]
    public void A_list_that_is_not_a_list_of_records_is_reported()
    {
        using var theme = Theme();

        var notAList = DataChecker.Check(Loaded(theme), JsonNode.Parse("""{ "properties": { "slug": "a" } }""")!.AsObject());
        var notRecords = DataChecker.Check(Loaded(theme), JsonNode.Parse("""{ "properties": [ "a", { "slug": "b" } ] }""")!.AsObject());

        Assert.That(notAList.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("data.json#properties", ProblemCodes.DataInvalidFieldType) }));
        Assert.That(notRecords.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("data.json#properties[0]", ProblemCodes.DataInvalidFieldType) }));
    }

    [Test]
    public void Lists_without_a_schema_and_lists_the_data_lacks_are_not_checked()
    {
        using var theme = Theme();
        var data = JsonNode.Parse("""{ "agents": [ { "anything": 1 } ] }""")!.AsObject();

        Assert.That(DataChecker.Check(Loaded(theme), data), Is.Empty);
    }

    [Test]
    public void The_path_names_the_data_file()
    {
        using var theme = Theme();
        var data = JsonNode.Parse("""{ "properties": [ {} ] }""")!.AsObject();

        Assert.That(DataChecker.Check(Loaded(theme), data, "edge.json").Single().Path, Is.EqualTo("edge.json#properties[0].slug"));
    }

    // Front doors

    private const string BadRecord = """{ "properties": [ { "slug": "a", "price": "15990" } ] }""";
    private const string Warning = "data.json#properties[0].price: data.invalid_field_type: warning: Must be a number, found text (\"15990\").";

    [Test]
    public async Task Validate_checks_the_theme_folders_data_json()
    {
        using var theme = Theme().With("data.json", BadRecord);

        var run = await CliRunner.RunAsync("validate", theme.Root);

        Assert.That((run.ExitCode, run.StdoutLines), Is.EqualTo((0, new[] { Warning })), "warnings: exit 0");
    }

    [Test]
    public async Task Validate_falls_back_to_dev_data_json()
    {
        using var theme = Theme().With("dev/data.json", BadRecord);

        var run = await CliRunner.RunAsync("validate", theme.Root);

        Assert.That(run.StdoutLines, Is.EqualTo(new[] { Warning }));
    }

    [Test]
    public async Task Validate_data_overrides_the_default()
    {
        using var theme = Theme().With("data.json", BadRecord).With("edge/clean.json", """{ "properties": [ { "slug": "a" } ] }""");

        var run = await CliRunner.RunAsync("validate", theme.Root, "--data", Path.Combine(theme.Root, "edge", "clean.json"));

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((0, "")));
    }

    [Test]
    public async Task Validate_with_an_unreadable_given_data_file_fails()
    {
        using var theme = Theme().With("broken.json", "{ nope");

        var run = await CliRunner.RunAsync("validate", theme.Root, "--data", Path.Combine(theme.Root, "broken.json"));

        Assert.That(run.ExitCode, Is.EqualTo(1));
        Assert.That(run.StdoutLines.Single(), Does.StartWith("broken.json:1: data.invalid_json: "));
    }

    [Test]
    public async Task Validate_leaves_an_unreadable_default_data_file_unchecked_with_a_note()
    {
        using var theme = Theme().With("data.json", "{ nope");

        var run = await CliRunner.RunAsync("validate", theme.Root);

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((0, "")), "the data file isn't part of the theme");
        Assert.That(run.Stderr, Does.Contain("not checked against the data schemas"));
    }

    [Test]
    public async Task Validate_with_a_missing_data_file_is_a_usage_error()
    {
        using var theme = Theme();

        var run = await CliRunner.RunAsync("validate", theme.Root, "--data", "missing.json");

        Assert.That(run.ExitCode, Is.EqualTo(2));
    }

    [Test]
    public async Task Render_reports_data_warnings_and_still_renders()
    {
        using var theme = Theme().With("data.json", BadRecord);

        var run = await CliRunner.RunAsync("render", theme.Root, "--layout", "home", "--data", Path.Combine(theme.Root, "data.json"));

        Assert.That((run.ExitCode, run.Stdout, run.StderrLines), Is.EqualTo((0, "<p>1</p>", new[] { Warning })));
    }

    [Test]
    public async Task Package_reports_data_warnings_and_still_writes()
    {
        using var theme = Theme().With("data.json", BadRecord);
        var folder = Path.Combine(theme.Root, "out");

        var run = await CliRunner.RunAsync("package", theme.Root, "--out", folder);

        Assert.That(run.ExitCode, Is.EqualTo(0), run.Stderr);
        Assert.That(run.StderrLines, Does.Contain(Warning));
        Assert.That(Directory.GetFiles(folder), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task Dev_prints_data_warnings_and_serves_the_page()
    {
        using var theme = Theme().With("dev/data.json", BadRecord);
        await using var server = await DevServerProcess.StartAsync(theme.Root);

        var home = await server.GetAsync("/");

        Assert.That(((int)home.Status, home.Body.Trim()), Is.EqualTo((200, "<p>1</p>")), "dev/data.json is used when there is no data.json");
        Assert.That(await server.WaitForOutputAsync(Warning), Is.True, server.Output);
    }

    [Test]
    public async Task Mcp_tools_report_data_warnings()
    {
        using var theme = Theme().With("data.json", BadRecord);
        await using var server = await McpServerProcess.StartAsync(theme.Root);

        var validate = (await server.CallToolAsync("validate_theme"))["structuredContent"]!;
        var render = (await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home" }))["structuredContent"]!;

        Assert.That((validate["valid"]!.GetValue<bool>(), validate["warnings"]!.GetValue<int>()), Is.EqualTo((true, 1)));
        Assert.That(validate["problems"]![0]!["text"]!.GetValue<string>(), Is.EqualTo(Warning));
        Assert.That(render["html"]!.GetValue<string>(), Is.EqualTo("<p>1</p>"));
        Assert.That(render["problems"]![0]!["text"]!.GetValue<string>(), Is.EqualTo(Warning));
    }
}
