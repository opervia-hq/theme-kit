using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary><see cref="DataSchemaScaffold"/>: a first data schema inferred from sample data (decision 0006, "MCP").</summary>
public class DataSchemaScaffoldTests
{
    private static DataSchemaScaffoldResult Infer(string records, string list = "items") =>
        DataSchemaScaffold.Infer(list, JsonNode.Parse($$"""{ "{{list}}": {{records}} }""")!.AsObject());

    private static JsonObject Fields(DataSchemaScaffoldResult result) =>
        JsonNode.Parse(result.File.Content)!["fields"]!.AsObject();

    private static string TypeOf(string records, string field) =>
        Fields(Infer(records))[field]!["type"]!.GetValue<string>();

    [TestCase("""[ { "f": "Maple" }, { "f": "2026-01-01" } ]""", "text", TestName = "Types_are_inferred(text)")]
    [TestCase("""[ { "f": "2026-01-01" }, { "f": "2026-03-01T10:30:00Z" } ]""", "date", TestName = "Types_are_inferred(date when every value is ISO 8601)")]
    [TestCase("""[ { "f": "2026-02-30" } ]""", "text", TestName = "Types_are_inferred(not a real date)")]
    [TestCase("""[ { "f": "/a" }, { "f": "https://example.com" } ]""", "text", TestName = "Types_are_inferred(links are text)")]
    [TestCase("""[ { "f": "#336699" } ]""", "text", TestName = "Types_are_inferred(colors are text)")]
    [TestCase("""[ { "f": 1 }, { "f": 2.5 } ]""", "number", TestName = "Types_are_inferred(number)")]
    [TestCase("""[ { "f": true }, { "f": false } ]""", "boolean", TestName = "Types_are_inferred(boolean)")]
    [TestCase("""[ { "f": { "url": "/a.jpg", "alt": "A" } } ]""", "image", TestName = "Types_are_inferred(image: an object with url)")]
    [TestCase("""[ { "f": { "city": "Springfield" } } ]""", "object", TestName = "Types_are_inferred(object)")]
    [TestCase("""[ { "f": [ "a", "b" ] } ]""", "list", TestName = "Types_are_inferred(list)")]
    [TestCase("""[ { "f": 1 }, { "f": "1" } ]""", "text", TestName = "Types_are_inferred(mixed values are text)")]
    [TestCase("""[ { "f": null }, { "f": 3 } ]""", "number", TestName = "Types_are_inferred(null says nothing)")]
    [TestCase("""[ { "f": null } ]""", "text", TestName = "Types_are_inferred(only null is text)")]
    public void Types_are_inferred(string records, string type)
    {
        Assert.That(TypeOf(records, "f"), Is.EqualTo(type));
    }

    [Test]
    public void Objects_and_lists_are_inferred_to_the_bottom()
    {
        var fields = Fields(Infer("""
            [ { "address": { "city": "A", "zip": 1 }, "photos": [ { "url": "/a.jpg" } ], "rooms": [ { "name": "Hall", "size": 12 } ], "tags": [ "x" ] },
              { "address": { "city": "B", "geo": { "lat": 1.5 } }, "photos": [], "rooms": [ { "name": "Kitchen", "floor": 2 } ], "tags": [] } ]
            """));

        Assert.That(fields.ToJsonString(), Is.EqualTo(JsonNode.Parse("""
            {
              "address": { "type": "object", "fields": { "city": { "type": "text" }, "zip": { "type": "number" }, "geo": { "type": "object", "fields": { "lat": { "type": "number" } } } } },
              "photos": { "type": "list", "item": { "type": "image" } },
              "rooms": { "type": "list", "item": { "type": "object", "fields": { "name": { "type": "text" }, "size": { "type": "number" }, "floor": { "type": "number" } } } },
              "tags": { "type": "list", "item": { "type": "text" } }
            }
            """)!.ToJsonString()));
    }

    [Test]
    public void Nothing_is_required_and_there_is_no_key()
    {
        var result = Infer("""[ { "slug": "a", "title": "A", "address": { "city": "X" }, "rooms": [ { "name": "Hall" } ] } ]""");

        Assert.That(result.File.Content, Does.Not.Contain("required").And.Not.Contain("\"key\""));
        Assert.That(JsonNode.Parse(result.File.Content)!["name"]!.GetValue<string>(), Is.EqualTo("items"));
        Assert.That(result.File.Path, Is.EqualTo("data/items.schema.json"));
    }

    [Test]
    public void Fields_keep_the_order_they_first_appear_in()
    {
        var fields = Fields(Infer("""[ { "b": 1, "a": 1 }, { "c": 1, "a": 1 } ]"""));
        Assert.That(fields.Select(p => p.Key), Is.EqualTo(new[] { "b", "a", "c" }));
    }

    [Test]
    public void Nesting_stops_at_the_limit_and_anything_deeper_is_text()
    {
        var result = Infer("""[ { "a": { "b": { "c": { "d": 1 } }, "l": [ [ [ 1 ] ] ] } } ]""");
        var a = Fields(result)["a"]!["fields"]!;

        Assert.That(a["b"]!["fields"]!["c"]!["type"]!.GetValue<string>(), Is.EqualTo("text"), "a third object level");
        Assert.That(a["l"]!["item"]!["type"]!.GetValue<string>(), Is.EqualTo("text"), "a list in a list in an object");
        Assert.That(result.Notes, Has.Some.StartsWith("a.b.c: an object below 2 levels of object and list; typed text.").And.Some.StartsWith("a.l[]: a list below"));
    }

    [Test]
    public void What_could_not_be_inferred_is_noted()
    {
        var result = Infer("""[ { "n": 1, "e": [], "o": {}, "z": null, "p": { "url": "javascript:x" } }, { "n": "x" }, 5 ]""");

        Assert.That(result.Notes, Is.EquivalentTo(new[]
        {
            "1 of the 3 records aren't objects; they were skipped, and the data checks report them.",
            "n: the sample mixes number and text; typed text, so the data checks report the other values.",
            "e: always empty in the sample; items typed text.",
            "o: always an empty object in the sample; typed text.",
            "z: only null in the sample; typed text.",
            "p: typed image, but some values aren't an image with a safe url (or have an alt that isn't text, or a width or height that isn't a number); the data checks report them.",
        }));
    }

    [TestCase("../evil")]
    [TestCase("a/b")]
    [TestCase("a\\b")]
    [TestCase("")]
    [TestCase(".hidden")]
    [TestCase("C:x")]
    [TestCase("a b")]
    public void List_names_that_are_not_plain_are_refused(string list)
    {
        var data = new JsonObject { [list] = new JsonArray(new JsonObject { ["a"] = 1 }) };
        Assert.That(() => DataSchemaScaffold.Infer(list, data), Throws.ArgumentException.With.Message.Contain("can't be scaffolded"));
    }

    [TestCase("properties")]
    [TestCase("open_houses")]
    [TestCase("Agents-2")]
    public void Plain_list_names_are_accepted(string list)
    {
        Assert.That(DataSchemaScaffold.IsValidListName(list), Is.True);
    }

    [TestCase("""{ "other": [] }""", "no list \"items\". Lists: \"other\".", TestName = "Unusable_samples_are_refused(missing list)")]
    [TestCase("""{ "items": { "a": 1 } }""", "isn't a list of records", TestName = "Unusable_samples_are_refused(not a list)")]
    [TestCase("""{ "items": [] }""", "no record with a field", TestName = "Unusable_samples_are_refused(empty list)")]
    [TestCase("""{ "items": [ {}, 1 ] }""", "no record with a field", TestName = "Unusable_samples_are_refused(no fields)")]
    public void Unusable_samples_are_refused(string data, string message)
    {
        Assert.That(() => DataSchemaScaffold.Infer("items", JsonNode.Parse(data)!.AsObject()), Throws.ArgumentException.With.Message.Contain(message));
    }

    [Test]
    public void Field_names_are_written_as_they_are()
    {
        Assert.That(Infer("""[ { "prix_€": 1, "名前": "x" } ]""").File.Content, Does.Contain("\"prix_€\"").And.Contain("\"名前\""));
    }

    private static IEnumerable<TestCaseData> Samples()
    {
        yield return new TestCaseData("""[ { "slug": "a", "price": 1, "listed": "2026-01-01", "photo": { "url": "/a.jpg", "width": 10 }, "address": { "city": "A", "geo": { "lat": 1 } }, "rooms": [ { "name": "Hall", "sizes": [ 1, 2 ] } ] } ]""").SetArgDisplayNames("every kind, at the limit");
        yield return new TestCaseData("""[ { "a": { "b": { "c": { "d": [ 1 ] } } }, "l": [ [ [ [ 1 ] ] ] ] } ]""").SetArgDisplayNames("too deep");
        yield return new TestCaseData("""[ { "e": [], "o": {}, "z": null, "m": [ { "url": "/a" }, { "x": 1 } ] } ]""").SetArgDisplayNames("empty, null and mixed items");
    }

    [TestCaseSource(nameof(Samples))]
    public void Every_scaffold_is_a_valid_schema_and_without_notes_the_sample_checks_clean(string records)
    {
        var data = JsonNode.Parse($$"""{ "items": {{records}} }""")!.AsObject();
        var result = DataSchemaScaffold.Infer("items", data);
        using var harness = new RenderHarness().With(result.File.Path, result.File.Content);

        var check = ThemeCheck.Run(harness.Theme.Root, TestEngine.Instance);

        Assert.That(check.Problems.Where(p => p.Code.StartsWith("data.", StringComparison.Ordinal)), Is.Empty, result.File.Content);
        if (result.Notes.Count == 0)
        {
            Assert.That(DataChecker.Check(check.Theme!, data), Is.Empty, result.File.Content);
        }
    }
}
