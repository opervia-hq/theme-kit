using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

public class ThemeLoaderTests
{
    private static string FixturePath(string name) =>
        Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", name);

    [Test]
    public void Font_options_load_as_strings_or_objects_and_write_back_the_same_way()
    {
        using var temp = new TempTheme()
            .With("theme.json", """
                { "formatVersion": 1, "name": "t", "version": "0.1.0", "tokens": { "font.heading": { "type": "font", "default": "Inter", "options": [
                  "Inter",
                  { "name": "Oswald", "fallback": "serif", "files": [ { "path": "fonts/o.woff2", "weight": 700, "style": "italic" }, { "path": "fonts/p.woff2" } ] } ] } } }
                """);

        var options = ThemeLoader.Load(temp.Root).Theme!.Manifest.Tokens["font.heading"].Options!;

        Assert.That(options[0], Is.EqualTo(new TokenOption { Name = "Inter" }));
        Assert.That((options[1].Name, options[1].Fallback), Is.EqualTo(("Oswald", "serif")));
        Assert.That(options[1].Files, Is.EqualTo(new[] { new FontFile { Path = "fonts/o.woff2", Weight = 700, Style = "italic" }, new FontFile { Path = "fonts/p.woff2" } }));
        Assert.That(System.Text.Json.JsonSerializer.Serialize(options[0]), Is.EqualTo("\"Inter\""));
        Assert.That(System.Text.Json.JsonSerializer.Serialize(new TokenOption[] { "Lato" }), Is.EqualTo("[\"Lato\"]"));
        Assert.That(System.Text.Json.JsonSerializer.Serialize(options[1]), Does.StartWith("{\"Name\":\"Oswald\",\"Fallback\":\"serif\",\"Files\":[{"));
    }

    [Test]
    public void Basic_theme_loads_without_problems()
    {
        var result = ThemeLoader.Load(FixturePath("basic-theme"));

        Assert.That(result.Problems, Is.Empty);
        var theme = result.Theme!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(theme.Manifest.FormatVersion, Is.EqualTo(1));
            Assert.That(theme.Manifest.Name, Is.EqualTo("basic"));
            Assert.That(theme.Manifest.Version, Is.EqualTo("0.1.0"));
            Assert.That(theme.Manifest.Tokens.Keys, Is.EquivalentTo(new[] { "color.primary", "font.heading", "radius.card", "density" }));
            Assert.That(theme.Manifest.Tokens["font.heading"].Options!.Select(o => o.Name), Is.EqualTo(new[] { "Inter", "Montserrat" }));
            Assert.That(theme.Manifest.Tokens["font.heading"].Options!.Select(o => (o.Fallback, o.Files)), Is.All.EqualTo((null as string, null as IReadOnlyList<FontFile>)));
            Assert.That(theme.Manifest.Tokens["color.primary"].Default, Is.EqualTo("#C8102E"));
            Assert.That(theme.Manifest.Brand["logo"].Required, Is.True);
            Assert.That(theme.Manifest.Brand["tagline"].MaxLength, Is.EqualTo(80));
            Assert.That(theme.Manifest.Defaults["hero"].Variant, Is.EqualTo("split"));
            Assert.That(theme.Manifest.Defaults["hero"].Fields["headline"]!.GetValue<string>(), Is.EqualTo("Find your next car"));
            Assert.That(theme.Manifest.Guardrails?.Contrast, Is.EqualTo("AA"));

            var home = theme.Layouts["home"];
            Assert.That(home.Path, Is.EqualTo("layouts/home.liquid"));
            Assert.That(home.FrontMatter.Data, Is.EqualTo(new LayoutDataSource { Source = "inventory", Mode = "list", PageSize = 24 }));
            Assert.That(home.Body, Does.StartWith("{% theme_styles %}"));
            Assert.That(home.BodyStartLine, Is.EqualTo(4));

            var hero = theme.Components["hero"];
            Assert.That(hero.TemplatePath, Is.EqualTo("components/hero/hero.liquid"));
            Assert.That(hero.Template, Does.Contain("{{ fields.headline }}"));
            Assert.That(hero.SchemaPath, Is.EqualTo("components/hero/hero.schema.json"));
            Assert.That(hero.Schema!.Variants, Is.EqualTo(new[] { "split", "full-bleed" }));
            Assert.That(hero.Schema.Fields["headline"].MaxLength, Is.EqualTo(70));
            Assert.That(hero.Schema.Fields["image"].Alt, Is.EqualTo("required"));

            Assert.That(theme.Snippets.Keys, Is.EqualTo(new[] { "vehicle-card" }));
            Assert.That(theme.Assets, Is.EqualTo(new[] { "theme.css" }));
        }
    }

    [Test]
    public void Missing_manifest_reports_theme_missing_manifest()
    {
        using var temp = new TempTheme().With("layouts/home.liquid", "hi");

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Theme, Is.Null);
        Assert.That(result.Problems, Is.EqualTo(new[]
        {
            new Problem("theme.json", ProblemCodes.ThemeMissingManifest, "theme.json is required at the theme root."),
        }));
    }

    [Test]
    public void Malformed_manifest_reports_theme_invalid_json_with_path_and_line()
    {
        using var temp = new TempTheme().WithManifest("""
            {
              "formatVersion": 1,
              "name": "broken",
              "tokens": { ,
            }
            """);

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Theme, Is.Null);
        var problem = result.Problems.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(problem.Code, Is.EqualTo(ProblemCodes.ThemeInvalidJson));
            Assert.That(problem.Path, Is.EqualTo("theme.json:4"));
            Assert.That(problem.Message, Does.Not.Contain("LineNumber"));
        }
    }

    [TestCase("""{ "tokens": [] }""", TestName = "Wrong shape (array for object)")]
    [TestCase("""{ "tokens": null }""", TestName = "Null for a required object")]
    [TestCase("""{ "name": "a", "name": "b" }""", TestName = "Duplicate property")]
    [TestCase("""{ "name": "a", }""", TestName = "Trailing comma")]
    [TestCase("""{ /* comment */ "name": "a" }""", TestName = "Comment")]
    [TestCase("null", TestName = "Literal null document")]
    [TestCase("", TestName = "Empty file")]
    public void Unreadable_manifest_json_reports_theme_invalid_json(string json)
    {
        using var temp = new TempTheme().WithManifest(json);

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Theme, Is.Null);
        Assert.That(result.Problems.Single().Code, Is.EqualTo(ProblemCodes.ThemeInvalidJson));
        Assert.That(result.Problems.Single().Path, Does.StartWith("theme.json"));
    }

    // A value of the wrong type: the full path from the file's root, what was expected and what was found, in words.
    // Never a .NET type name (System.String, IReadOnlyList`1[…]) and never a path relative to a font option.

    private const string FontToken = """
        "font.heading": { "type": "font", "default": "Oswald", "options": [ OPTION ] }
        """;

    private static string FontOption(string files) =>
        FontToken.Replace("OPTION", $$"""{ "name": "Oswald", "fallback": "sans-serif", "files": {{files}} }""", StringComparison.Ordinal);

    [TestCase("""{ "tokens": { "radius.card": { "type": "length", "default": 8 } } }""",
        "$.tokens['radius.card'].default must be text, found a number (8).", TestName = "Wrong_type_message(text)")]
    [TestCase("""{ "formatVersion": "1" }""",
        "$.formatVersion must be a number, found text (\"1\").", TestName = "Wrong_type_message(number)")]
    [TestCase("""{ "formatVersion": 1.5 }""",
        "$.formatVersion must be a whole number, found a number (1.5).", TestName = "Wrong_type_message(whole number)")]
    [TestCase("""{ "brand": { "logo": { "type": "image", "required": "yes" } } }""",
        "$.brand.logo.required must be true or false, found text (\"yes\").", TestName = "Wrong_type_message(true or false)")]
    [TestCase("""{ "brand": { "logo": { "type": "image", "required": null } } }""",
        "$.brand.logo.required must be true or false, found null.", TestName = "Wrong_type_message(true or false, null)")]
    [TestCase("""{ "tokens": { FONT } }""",
        "$.tokens['font.heading'].options[0].files must be a list of font files, found text (\"oops\").", TestName = "Wrong_type_message(list, inside a font option)")]
    [TestCase("""{ "tokens": [] }""",
        "$.tokens must be an object, found a list.", TestName = "Wrong_type_message(object)")]
    [TestCase("""{ "tokens": null }""",
        "$.tokens must be an object, found null.", TestName = "Wrong_type_message(object, null)")]
    [TestCase("""{ "tokens": { "color.primary": "#fff" } }""",
        "$.tokens['color.primary'] must be an object, found text (\"#fff\").", TestName = "Wrong_type_message(object, a token)")]
    [TestCase("""{ "defaults": { "home-inventory": { "variant": 2 } } }""",
        "$.defaults.home-inventory.variant must be text, found a number (2).", TestName = "Wrong_type_message(text, in a section's defaults)")]
    public void Wrong_type_message(string json, string message)
    {
        using var temp = new TempTheme().WithManifest(json.Replace("FONT", FontOption("\"oops\""), StringComparison.Ordinal));

        var problem = ThemeLoader.Load(temp.Root).Problems.Single();

        Assert.That(problem.Code, Is.EqualTo(ProblemCodes.ThemeInvalidJson));
        Assert.That(problem.Message, Is.EqualTo(message));
    }

    [TestCase("""[ { "path": "fonts/a.woff2", "weight": "700" } ]""",
        "$.tokens['font.heading'].options[0].files[0].weight must be a number, found text (\"700\").", TestName = "Wrong_type_in_a_font_file(weight)")]
    [TestCase("""[ { "path": 7 } ]""",
        "$.tokens['font.heading'].options[0].files[0].path must be text, found a number (7).", TestName = "Wrong_type_in_a_font_file(path)")]
    [TestCase("""[ "fonts/a.woff2" ]""",
        "$.tokens['font.heading'].options[0].files[0] must be an object, found text (\"fonts/a.woff2\").", TestName = "Wrong_type_in_a_font_file(file as text)")]
    public void Wrong_type_in_a_font_file_has_the_full_path(string files, string message)
    {
        using var temp = new TempTheme().WithManifest($$"""{ "tokens": { {{FontOption(files)}} } }""");

        Assert.That(ThemeLoader.Load(temp.Root).Problems.Single().Message, Is.EqualTo(message));
    }

    [TestCase("""{ "name": "a", "name": "b" }""", "$ gives \"name\" more than once.", TestName = "Duplicate_name_message(top level)")]
    [TestCase("""{ "tokens": { OPTION } }""", "$.tokens['font.heading'].options[0] gives \"name\" more than once.", TestName = "Duplicate_name_message(inside a font option)")]
    public void Duplicate_name_message_has_the_full_path(string json, string message)
    {
        var option = FontToken.Replace("OPTION", """{ "name": "Oswald", "name": "Other" }""", StringComparison.Ordinal);
        using var temp = new TempTheme().WithManifest(json.Replace("OPTION", option, StringComparison.Ordinal));

        var problem = ThemeLoader.Load(temp.Root).Problems.Single();

        Assert.That(problem.Code, Is.EqualTo(ProblemCodes.ThemeInvalidJson));
        Assert.That(problem.Message, Is.EqualTo(message));
    }

    [Test]
    public void Wrong_type_in_a_font_option_list()
    {
        using var temp = new TempTheme().WithManifest($$"""{ "tokens": { {{FontToken.Replace("OPTION", "\"Inter\", 5", StringComparison.Ordinal)}} } }""");

        Assert.That(ThemeLoader.Load(temp.Root).Problems.Single().Message,
            Is.EqualTo("$.tokens['font.heading'].options[1] must be text or an object with a \"name\", found a number (5)."));
    }

    [TestCase("""{ "name": "hero", "variants": [ "split", 5 ] }""",
        "$.variants[1] must be text, found a number (5).", TestName = "Wrong_type_in_a_schema(list item)")]
    [TestCase("""{ "name": "hero", "variants": "split" }""",
        "$.variants must be a list of text values, found text (\"split\").", TestName = "Wrong_type_in_a_schema(list)")]
    [TestCase("""{ "name": "hero", "variants": [ "split" ], "fields": { "nav": { "type": "list", "item": { "label": { "type": "text", "maxLength": "24" } } } } }""",
        "$.fields.nav.item.label.maxLength must be a number, found text (\"24\").", TestName = "Wrong_type_in_a_schema(list item field)")]
    public void Wrong_type_in_a_component_schema(string schema, string message)
    {
        using var temp = new TempTheme()
            .WithManifest()
            .With("components/hero/hero.liquid", "<h1></h1>")
            .With("components/hero/hero.schema.json", schema);

        var problem = ThemeLoader.Load(temp.Root).Problems.Single();

        Assert.That(problem.Path, Is.EqualTo("components/hero/hero.schema.json:1"));
        Assert.That(problem.Message, Is.EqualTo(message));
    }

    [Test]
    public void Wrong_type_in_layout_front_matter()
    {
        using var temp = new TempTheme()
            .WithManifest()
            .With("layouts/home.liquid", "---\n{ \"data\": { \"source\": \"inventory\", \"pageSize\": \"24\" } }\n---\n<p></p>\n");

        var problem = ThemeLoader.Load(temp.Root).Problems.Single();

        Assert.That(problem.Code, Is.EqualTo(ProblemCodes.LayoutInvalidFrontMatter));
        Assert.That(problem.Message, Is.EqualTo("$.data.pageSize must be a number, found text (\"24\")."));
    }

    [Test]
    public void Wrong_type_message_shows_the_line()
    {
        using var temp = new TempTheme().WithManifest("{\n  \"tokens\": {\n    \"radius.card\": { \"type\": \"length\",\n      \"default\": 8 } } }");

        Assert.That(ThemeLoader.Load(temp.Root).Problems.Single().Path, Is.EqualTo("theme.json:4"));
    }

    [Test]
    public void Unknown_properties_warn_and_are_ignored()
    {
        using var temp = new TempTheme().WithManifest("""{ "formatVersion": 1, "futureKey": { "x": 1 } }""");

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Problems, Is.EqualTo(new[]
        {
            new Problem("theme.json:1", ProblemCodes.ThemeUnknownProperty, "Unknown property \"futureKey\": it is ignored.", ProblemSeverity.Warning),
        }));
        Assert.That(result.Theme!.Manifest.FormatVersion, Is.EqualTo(1));
    }

    [Test]
    public void Malformed_component_schema_reports_theme_invalid_json_at_schema_path()
    {
        using var temp = new TempTheme()
            .WithManifest()
            .With("components/hero/hero.liquid", "<h1></h1>")
            .With("components/hero/hero.schema.json", "{\n  \"variants\": [\"split\",\n}");

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Problems.Single().Code, Is.EqualTo(ProblemCodes.ThemeInvalidJson));
        Assert.That(result.Problems.Single().Path, Is.EqualTo("components/hero/hero.schema.json:3"));
        var hero = result.Theme!.Components["hero"];
        Assert.That(hero.Schema, Is.Null);
        Assert.That(hero.Template, Is.EqualTo("<h1></h1>"));
    }

    [Test]
    public void Component_with_missing_files_still_loads_for_the_validator()
    {
        using var temp = new TempTheme().WithManifest().With("components/hero/readme.txt", "");

        var hero = ThemeLoader.Load(temp.Root).Theme!.Components["hero"];

        Assert.That(hero, Is.EqualTo(new Component("hero", null, null, null, null)));
    }

    [Test]
    public void Layout_without_front_matter_is_all_body()
    {
        using var temp = new TempTheme().WithManifest().With("layouts/about.liquid", "<p>About</p>\n---\n");

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Problems, Is.Empty);
        var about = result.Theme!.Layouts["about"];
        Assert.That(about.FrontMatter, Is.EqualTo(LayoutFrontMatter.Empty));
        Assert.That(about.Body, Is.EqualTo("<p>About</p>\n---\n"));
        Assert.That(about.BodyStartLine, Is.EqualTo(1));
    }

    [Test]
    public void Layout_front_matter_accepts_crlf_and_trailing_spaces_on_fences()
    {
        using var temp = new TempTheme().WithManifest()
            .With("layouts/vehicle.liquid", "--- \r\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"record\", \"key\": \"slug\" } }\r\n---\r\n<h1>{{ record.model }}</h1>\r\n");

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Problems, Is.Empty);
        var vehicle = result.Theme!.Layouts["vehicle"];
        Assert.That(vehicle.FrontMatter.Data, Is.EqualTo(new LayoutDataSource { Source = "inventory", Mode = "record", Key = "slug" }));
        Assert.That(vehicle.Body, Is.EqualTo("<h1>{{ record.model }}</h1>\r\n"));
        Assert.That(vehicle.BodyStartLine, Is.EqualTo(4));
    }

    [Test]
    public void Unclosed_front_matter_reports_layout_invalid_front_matter_on_line_1()
    {
        using var temp = new TempTheme().WithManifest().With("layouts/home.liquid", "---\n{ \"data\": {} }\n<h1>Hi</h1>\n");

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Problems.Single().Code, Is.EqualTo(ProblemCodes.LayoutInvalidFrontMatter));
        Assert.That(result.Problems.Single().Path, Is.EqualTo("layouts/home.liquid:1"));
        Assert.That(result.Theme!.Layouts, Does.Not.ContainKey("home"));
    }

    [Test]
    public void Invalid_front_matter_json_reports_the_line_in_the_layout_file()
    {
        using var temp = new TempTheme().WithManifest()
            .With("layouts/home.liquid", "---\n{\n  \"data\": { \"pageSize\": \"ten\" }\n}\n---\n<h1>Hi</h1>\n");

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Problems.Single().Code, Is.EqualTo(ProblemCodes.LayoutInvalidFrontMatter));
        Assert.That(result.Problems.Single().Path, Is.EqualTo("layouts/home.liquid:3"));
    }

    [Test]
    public void Empty_front_matter_reports_layout_invalid_front_matter()
    {
        using var temp = new TempTheme().WithManifest().With("layouts/home.liquid", "---\n---\n<h1>Hi</h1>\n");

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Problems.Single().Code, Is.EqualTo(ProblemCodes.LayoutInvalidFrontMatter));
    }

    [Test]
    public void Problems_from_several_files_are_all_reported()
    {
        using var temp = new TempTheme()
            .WithManifest("{")
            .With("layouts/home.liquid", "---\n{\n")
            .With("components/hero/hero.schema.json", "[");

        var result = ThemeLoader.Load(temp.Root);

        Assert.That(result.Problems.Select(p => p.Code), Is.EquivalentTo(new[]
        {
            ProblemCodes.ThemeInvalidJson, ProblemCodes.LayoutInvalidFrontMatter, ProblemCodes.ThemeInvalidJson,
        }));
    }

    [Test]
    public void Missing_theme_directory_throws()
    {
        var missing = Path.Combine(Path.GetTempPath(), "opervia-theme-tests", "does-not-exist", Guid.NewGuid().ToString("N"));

        Assert.That(() => ThemeLoader.Load(missing), Throws.InstanceOf<DirectoryNotFoundException>());
    }
}
