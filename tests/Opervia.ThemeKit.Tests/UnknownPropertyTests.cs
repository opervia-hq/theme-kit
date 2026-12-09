using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary><c>theme.unknown_property</c> (open question 1): properties the format doesn't define warn, with a suggestion.</summary>
public class UnknownPropertyTests
{
    private static (string Path, string Message)[] Unknown(RenderHarness harness) => ThemeCheck.Run(harness.Theme.Root, TestEngine.Instance).Problems
        .Where(p => p.Code == ProblemCodes.ThemeUnknownProperty)
        .Select(p => (p.Path, p.Message))
        .ToArray();

    private static RenderHarness WithManifest(string manifest) => new RenderHarness().With("theme.json", manifest);

    [Test]
    public void A_misspelled_top_level_property_warns_at_its_line_with_a_suggestion()
    {
        using var harness = WithManifest("""
            { "formatVersion": 1, "name": "t", "version": "0.1.0",
              "tokens": { "color.primary": { "type": "color", "default": "#C8102E" } },
              "brand": { "tagline": { "type": "text" } },
              "gardrails": { "contrast": "AA" } }
            """);

        Assert.That(Unknown(harness), Is.EqualTo(new[] { ("theme.json:4", "Unknown property \"gardrails\": it is ignored. Did you mean \"guardrails\"?") }));
    }

    [Test]
    public void A_misspelled_known_property_is_suggested()
    {
        using var harness = WithManifest("""
            { "formatVersion": 1, "name": "t", "version": "0.1.0", "verison": "x",
              "tokens": { "color.primary": { "type": "color", "default": "#C8102E" } },
              "brand": { "tagline": { "type": "text" } } }
            """);

        Assert.That(Unknown(harness).Single().Message, Is.EqualTo("Unknown property \"verison\": it is ignored. Did you mean \"version\"?"));
    }

    [TestCase("\"color.primary\": { \"type\": \"color\", \"default\": \"#C8102E\", \"defualt\": \"#000\" }", "tokens.color.primary.defualt", "default", TestName = "Nested_properties_are_checked(token)")]
    [TestCase("\"color.primary\": { \"type\": \"color\", \"default\": \"#C8102E\" }, \"font.body\": { \"type\": \"font\", \"default\": \"Inter\", \"options\": [\"Inter\", { \"name\": \"Lora\", \"fallbak\": \"serif\" }] }", "tokens.font.body.options[1].fallbak", "fallback", TestName = "Nested_properties_are_checked(token option object)")]
    public void Nested_properties_are_checked(string tokens, string property, string suggestion)
    {
        using var harness = WithManifest($$"""
            { "formatVersion": 1, "name": "t", "version": "0.1.0",
              "tokens": { {{tokens}} },
              "brand": { "tagline": { "type": "text" } } }
            """);

        Assert.That(Unknown(harness).Select(p => p.Message), Is.EqualTo(new[] { $"Unknown property \"{property}\": it is ignored. Did you mean \"{suggestion}\"?" }));
    }

    [Test]
    public void Brand_and_defaults_are_checked_but_their_names_and_values_are_free()
    {
        using var harness = WithManifest("""
            { "formatVersion": 1, "name": "t", "version": "0.1.0",
              "tokens": { "color.primary": { "type": "color", "default": "#C8102E" } },
              "brand": { "tagline": { "type": "text", "maxLenght": 80 }, "any-name-at-all": { "type": "text" } },
              "defaults": { "hero": { "varient": "split", "fields": { "headline": "Hi", "cta": { "anything": ["goes"] } } } } }
            """);

        Assert.That(Unknown(harness).Select(p => p.Message), Is.EquivalentTo(new[]
        {
            "Unknown property \"brand.tagline.maxLenght\": it is ignored. Did you mean \"maxLength\"?",
            "Unknown property \"defaults.hero.varient\": it is ignored. Did you mean \"variant\"?",
        }));
    }

    [Test]
    public void Component_schemas_are_checked()
    {
        using var harness = new RenderHarness().With("components/hero/hero.schema.json", """
            { "name": "hero", "variants": ["split", "full-bleed"], "descripton": "x",
              "fields": {
                "headline": { "type": "text", "default": "Schema headline", "maxlength": 70 },
                "cta": { "type": "text", "default": { "free": "json" } } } }
            """);

        Assert.That(Unknown(harness), Is.EquivalentTo(new[]
        {
            ("components/hero/hero.schema.json:1", "Unknown property \"descripton\": it is ignored."),
            ("components/hero/hero.schema.json:3", "Unknown property \"fields.headline.maxlength\": it is ignored. Did you mean \"maxLength\"?"),
        }));
    }

    [Test]
    public void Data_schemas_are_checked_to_the_bottom()
    {
        using var harness = new RenderHarness().With("data/inventory.schema.json", """
            { "name": "inventory", "kye": "slug",
              "fields": {
                "slug": { "type": "text", "required": true },
                "model": { "type": "text" }, "price": { "type": "number" }, "link": { "type": "text" }, "photo": { "type": "text" },
                "scheme": { "type": "text" }, "other": { "type": "text" }, "color": { "type": "text" },
                "address": { "type": "object", "fields": { "city": { "type": "text", "requried": true } } },
                "photos": { "type": "list", "itme": { "type": "image" } } } }
            """);

        Assert.That(Unknown(harness).Select(p => p.Message), Is.EquivalentTo(new[]
        {
            "Unknown property \"kye\": it is ignored. Did you mean \"key\"?",
            "Unknown property \"fields.address.fields.city.requried\": it is ignored. Did you mean \"required\"?",
            "Unknown property \"fields.photos.itme\": it is ignored. Did you mean \"item\"?",
        }));
    }

    [Test]
    public void Front_matter_is_checked_with_the_line_in_the_layout()
    {
        using var harness = new RenderHarness().With("layouts/home.liquid", "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\",\n  \"pagesize\": 24 } }\n---\n<p></p>");

        Assert.That(Unknown(harness), Is.EqualTo(new[] { ("layouts/home.liquid:3", "Unknown property \"data.pagesize\": it is ignored. Did you mean \"pageSize\"?") }));
    }

    [Test]
    public void A_valid_theme_has_none_and_the_warning_blocks_nothing()
    {
        using var clean = new RenderHarness();
        Assert.That(Unknown(clean), Is.Empty);

        using var harness = WithManifest(RenderHarness.Manifest.Replace("\"version\": \"0.1.0\",", "\"version\": \"0.1.0\", \"extra\": 1,"));
        var check = ThemeCheck.Run(harness.Theme.Root, TestEngine.Instance);
        Assert.That((check.IsValid, check.Renderer is not null, check.Warnings.Single().Code), Is.EqualTo((true, true, ProblemCodes.ThemeUnknownProperty)));
    }

    [Test]
    public void Invalid_json_gives_only_its_error()
    {
        using var harness = WithManifest("""{ "formatVersion": 1, "nmae": "t", }""");
        Assert.That(ThemeCheck.Run(harness.Theme.Root, TestEngine.Instance).Problems.Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.ThemeInvalidJson }));
    }

    [Test]
    public async Task Site_json_keeps_its_own_rules()
    {
        using var harness = new RenderHarness().With("site.json", """{ "tokenz": {}, "sections": {} }""");

        var run = await CliRunner.RunAsync("render", harness.Theme.Root, "--layout", "home", "--site", Path.Combine(harness.Theme.Root, "site.json"), "--data", WriteData(harness));

        Assert.That(run.Stderr, Does.Not.Contain(ProblemCodes.ThemeUnknownProperty));
    }

    [Test]
    public async Task Validate_prints_it_and_exits_0()
    {
        using var harness = WithManifest(RenderHarness.Manifest.Replace("\"formatVersion\": 1,", "\"formatVersion\": 1, \"nmae\": \"x\","));

        var run = await CliRunner.RunAsync("validate", harness.Theme.Root);

        Assert.That(run.ExitCode, Is.EqualTo(0));
        Assert.That(run.StdoutLines, Does.Contain("theme.json:1: theme.unknown_property: warning: Unknown property \"nmae\": it is ignored. Did you mean \"name\"?"));
    }

    private static string WriteData(RenderHarness harness)
    {
        var file = Path.Combine(harness.Theme.Root, "data.json");
        File.WriteAllText(file, RenderHarness.Inventory().ToJsonString());
        return file;
    }
}
