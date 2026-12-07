using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

/// <summary><c>data/&lt;list&gt;.schema.json</c> (decision 0006): loading, the schema rules, nesting and <c>data.missing_schema</c>.</summary>
public class DataSchemaTests
{
    private const string Path = "data/properties.schema.json";

    /// <summary>The decision's example: every type, nesting at the limit, a key.</summary>
    private const string Example = """
        {
          "name": "properties",
          "key": "slug",
          "fields": {
            "slug":        { "type": "text", "required": true },
            "title":       { "type": "text", "required": true, "maxLength": 120 },
            "status":      { "type": "choice", "options": ["for-sale", "for-rent", "sold", "under-offer"] },
            "price":       { "type": "number" },
            "featured":    { "type": "boolean" },
            "website":     { "type": "link" },
            "accent":      { "type": "color" },
            "listed":      { "type": "date" },
            "description": { "type": "markdown" },
            "address":     { "type": "object", "fields": { "street": { "type": "text" }, "city": { "type": "text" } } },
            "photos":      { "type": "list", "item": { "type": "image" } },
            "agent":       { "type": "object", "fields": { "name": { "type": "text" }, "photo": { "type": "image" } } }
          }
        }
        """;

    private static TempTheme Theme(string? schema = Example, string key = "slug")
    {
        var theme = new TempTheme()
            .With("theme.json", """{ "formatVersion": 1, "name": "t", "version": "0.1.0" }""")
            .With("layouts/home.liquid", "---\n{ \"data\": { \"source\": \"properties\", \"mode\": \"list\" } }\n---\n<p></p>")
            .With("layouts/property.liquid", $"---\n{{ \"data\": {{ \"source\": \"properties\", \"mode\": \"record\", \"key\": \"{key}\" }} }}\n---\n<p></p>");
        return schema is null ? theme : theme.With(Path, schema);
    }

    private static (string Path, string Code)[] Problems(TempTheme theme) =>
        ThemeValidator.Validate(ThemeLoader.Load(theme.Root)).Select(p => (p.Path, p.Code)).ToArray();

    /// <summary>The example with one field replaced, as JSON for the <c>fields</c> object.</summary>
    private static string WithFields(string fields, string key = "") =>
        $$"""{ "name": "properties", {{key}} "fields": { {{fields}} } }""";

    [Test]
    public void The_example_schema_is_valid_and_loaded()
    {
        using var theme = Theme();
        var loaded = ThemeLoader.Load(theme.Root);

        Assert.That(ThemeValidator.Validate(loaded), Is.Empty);
        var file = loaded.Theme!.DataSchemas["properties"];
        Assert.That((file.Path, file.Schema!.Key, file.Schema.Fields.Count), Is.EqualTo((Path, "slug", 12)));
        Assert.That(file.Schema.Fields["photos"].Item!.Type, Is.EqualTo("image"));
        Assert.That(file.Schema.Fields["slug"].Required, Is.True);
        Assert.That(file.Schema.Fields["price"].Required, Is.False);
    }

    [Test]
    public void Only_schema_files_directly_inside_data_are_loaded()
    {
        using var theme = Theme()
            .With("data/notes.md", "not a schema")
            .With("data/sample.json", "{}")
            .With("data/old/agents.schema.json", "{ not even JSON");

        Assert.That(ThemeLoader.Load(theme.Root).Theme!.DataSchemas.Keys, Is.EqualTo(new[] { "properties" }));
        Assert.That(Problems(theme), Is.Empty);
    }

    // data.missing_schema

    [Test]
    public void A_layout_reading_a_list_without_a_schema_is_a_warning()
    {
        using var theme = Theme(schema: null);
        var problems = ThemeValidator.Validate(ThemeLoader.Load(theme.Root));

        Assert.That(problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[]
        {
            ("layouts/home.liquid", ProblemCodes.DataMissingSchema),
            ("layouts/property.liquid", ProblemCodes.DataMissingSchema),
        }));
        Assert.That(problems.Select(p => p.Severity), Has.All.EqualTo(ProblemSeverity.Warning));
        Assert.That(problems[0].Message, Does.Contain("data/properties.schema.json"));
    }

    [Test]
    public void A_layout_without_data_needs_no_schema()
    {
        using var theme = new TempTheme()
            .With("theme.json", """{ "formatVersion": 1, "name": "t", "version": "0.1.0" }""")
            .With("layouts/home.liquid", "<p>No data</p>");

        Assert.That(Problems(theme), Is.Empty);
    }

    [Test]
    public void An_unreadable_schema_is_reported_once_and_not_also_missing()
    {
        using var theme = Theme("{ \"name\": \"properties\", ");

        Assert.That(Problems(theme).Select(p => (p.Path.Split(':')[0], p.Code)), Is.EqualTo(new[] { (Path, ProblemCodes.DataInvalidSchema) }));
    }

    // data.invalid_schema

    [TestCase("""{ "name": "agents", "fields": {} }""", TestName = "Invalid_schema(name is not the file name)")]
    [TestCase("""{ "fields": {} }""", TestName = "Invalid_schema(no name)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "richtext" } } }""", TestName = "Invalid_schema(a component-only type)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "integer" } } }""", TestName = "Invalid_schema(unknown type)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "required": true } } }""", TestName = "Invalid_schema(no type)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "choice" } } }""", TestName = "Invalid_schema(choice without options)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "choice", "options": [] } } }""", TestName = "Invalid_schema(choice with no options)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "text", "maxLength": 0 } } }""", TestName = "Invalid_schema(maxLength 0)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "object" } } }""", TestName = "Invalid_schema(object without fields)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "object", "fields": {} } } }""", TestName = "Invalid_schema(object with no fields)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "list" } } }""", TestName = "Invalid_schema(list without item)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "list", "item": { "type": "object", "fields": {} } } } }""", TestName = "Invalid_schema(list of objects with no fields)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "list", "item": { "type": "nope" } } } }""", TestName = "Invalid_schema(list item of an unknown type)")]
    [TestCase("""{ "name": "properties", "fields": { "a": { "type": "object", "fields": { "b": { "type": "nope" } } } } }""", TestName = "Invalid_schema(object field of an unknown type)")]
    [TestCase("""{ "name": "properties", "key": "slug", "fields": { "title": { "type": "text" } } }""", TestName = "Invalid_schema(key is not a field)")]
    [TestCase("""{ "name": "properties", "key": "slug", "fields": { "slug": { "type": "boolean" } } }""", TestName = "Invalid_schema(key field is boolean)")]
    [TestCase("""{ "name": "properties", "key": "slug", "fields": { "slug": { "type": "date" } } }""", TestName = "Invalid_schema(key field is a date)")]
    [TestCase("""{ "name": "properties", "fields": { "x": { "type": "text", "required": "yes" } } }""", TestName = "Invalid_schema(required is not a boolean)")]
    [TestCase("""{ "name": "properties", "fields": [] }""", TestName = "Invalid_schema(fields is not an object)")]
    [TestCase("""{ "name": "properties", "fields": {}, }""", TestName = "Invalid_schema(not strict JSON)")]
    public void Invalid_schema(string schema)
    {
        using var theme = Theme(schema, key: "slug");

        Assert.That(Problems(theme).Select(p => (p.Path.Split(':')[0], p.Code)), Is.EqualTo(new[] { (Path, ProblemCodes.DataInvalidSchema) }));
    }

    [TestCase("text")]
    [TestCase("number")]
    public void A_key_may_be_text_or_number(string type)
    {
        using var theme = Theme($$"""{ "name": "properties", "key": "id", "fields": { "id": { "type": "{{type}}" } } }""", key: "id");

        Assert.That(Problems(theme), Is.Empty);
    }

    [Test]
    public void A_record_layout_must_use_the_schemas_key()
    {
        using var theme = Theme(key: "title");

        Assert.That(Problems(theme), Is.EqualTo(new[] { ("layouts/property.liquid", ProblemCodes.DataInvalidSchema) }));
    }

    [Test]
    public void Without_a_schema_key_any_layout_key_is_fine()
    {
        using var theme = Theme(WithFields("""  "title": { "type": "text" }  """), key: "title");

        Assert.That(Problems(theme), Is.Empty);
    }

    // Nesting: at most two levels of object and list below the record.

    [TestCase(""" "a": { "type": "object", "fields": { "b": { "type": "object", "fields": { "c": { "type": "text" } } } } } """, TestName = "Two_levels_are_allowed(object in object)")]
    [TestCase(""" "a": { "type": "list", "item": { "type": "list", "item": { "type": "text" } } } """, TestName = "Two_levels_are_allowed(list of lists)")]
    [TestCase(""" "a": { "type": "list", "item": { "type": "object", "fields": { "b": { "type": "list", "item": { "type": "image" } } } } } """, TestName = "Two_levels_are_allowed(list of objects holding a list)")]
    [TestCase(""" "a": { "type": "object", "fields": { "b": { "type": "list", "item": { "type": "object", "fields": { "c": { "type": "number" } } } } } } """, TestName = "Two_levels_are_allowed(object holding a list of objects)")]
    public void Two_levels_are_allowed(string fields)
    {
        using var theme = Theme(WithFields(fields));

        Assert.That(Problems(theme), Is.Empty);
    }

    [TestCase(""" "a": { "type": "object", "fields": { "b": { "type": "object", "fields": { "c": { "type": "object", "fields": { "d": { "type": "text" } } } } } } } """, TestName = "Three_levels_are_too_deep(object in object in object)")]
    [TestCase(""" "a": { "type": "list", "item": { "type": "list", "item": { "type": "list", "item": { "type": "text" } } } } """, TestName = "Three_levels_are_too_deep(list of lists of lists)")]
    [TestCase(""" "a": { "type": "list", "item": { "type": "object", "fields": { "b": { "type": "object", "fields": { "c": { "type": "list", "item": { "type": "text" } } } } } } } """, TestName = "Three_levels_are_too_deep(a list in an object in a list of objects)")]
    public void Three_levels_are_too_deep(string fields)
    {
        using var theme = Theme(WithFields(fields));

        Assert.That(Problems(theme), Is.EqualTo(new[] { (Path, ProblemCodes.DataNestingTooDeep) }));
    }

    [Test]
    public void A_package_carries_its_schemas()
    {
        using var theme = Theme();
        var files = ThemeFiles.FromFolder(theme.Root).Files;

        Assert.That(files.Paths, Does.Contain(Path));
        Assert.That(ThemeValidator.Validate(ThemeLoader.Load(files)), Is.Empty);
        Assert.That(ThemeLoader.Load(files).Theme!.DataSchemas["properties"].Schema!.Fields.Keys, Is.EquivalentTo(ThemeLoader.Load(theme.Root).Theme!.DataSchemas["properties"].Schema!.Fields.Keys));
    }
}
