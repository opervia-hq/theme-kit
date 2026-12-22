using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// <see cref="ThemePages.List"/> (decision 0008): every page a theme serves for given data, at paths the routes match
/// back, through the public API alone.
/// </summary>
public class ThemePagesTests
{
    [Test]
    public void Lists_home_and_one_page_per_record()
    {
        using var harness = new RenderHarness();
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;

        var pages = ThemePages.List(theme, RenderHarness.Inventory());

        Assert.That(pages.Select(p => (p.Layout, p.Source, p.Key, p.Path, p.RecordIndex)), Is.EqualTo(new (string, string?, string?, string, int?)[]
        {
            ("home", "inventory", null, "/", null),
            ("vehicle", "inventory", "a", "/vehicle/a", 0),
            ("vehicle", "inventory", "b", "/vehicle/b", 1),
            ("vehicle", "inventory", "c", "/vehicle/c", 2),
        }));
    }

    [Test]
    public void Lists_layouts_without_data_and_list_layouts_even_when_their_list_is_missing()
    {
        using var harness = new RenderHarness()
            .With("layouts/about.liquid", "<p>About</p>")
            .With("layouts/listing.liquid", """
                ---
                { "data": { "source": "inventory", "mode": "list" } }
                ---
                {% for record in records %}{{ record.model }}{% endfor %}
                """);
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;

        var pages = ThemePages.List(theme, null);

        // No data: no record pages, but the list pages are still the theme's (rendering them reports the missing list).
        Assert.That(pages.Select(p => (p.Path, p.Source)), Is.EqualTo(new (string, string?)[] { ("/about", null), ("/", "inventory"), ("/listing", "inventory") }));
    }

    [Test]
    public void A_layout_named_assets_has_no_pages()
    {
        // /assets/… is the theme's assets folder, so no path reaches this layout.
        using var harness = new RenderHarness().With("layouts/assets.liquid", "<p>Never served</p>");
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;

        Assert.That(ThemePages.List(theme, RenderHarness.Inventory()).Select(p => p.Layout), Has.None.EqualTo("assets"));
    }

    [Test]
    public void Keys_are_written_as_text_by_the_record_key_rule()
    {
        using var harness = new RenderHarness();
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;
        var data = JsonNode.Parse("""
            { "inventory": [ { "slug": 4.2e1 }, { "slug": -0.50 }, { "slug": true }, { "slug": "042" } ] }
            """)!.AsObject();

        Assert.That(RecordPages(theme, data).Select(p => p.Key), Is.EqualTo(new[] { "42", "-0.5", "true", "042" }));
    }

    [Test]
    public void Records_the_renderer_would_never_show_have_no_page()
    {
        using var harness = new RenderHarness();
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;
        var data = JsonNode.Parse("""
            { "inventory": [
                { "slug": "a", "model": "First" },
                { "slug": "a", "model": "Same key, never shown" },
                { "model": "No key" },
                { "slug": null },
                { "slug": { "nested": 1 } },
                { "slug": [ "x" ] },
                { "slug": 1e300 },
                "not an object",
                null,
                { "slug": "b" } ] }
            """)!.AsObject();

        Assert.That(RecordPages(theme, data).Select(p => (p.Key, p.RecordIndex)), Is.EqualTo(new (string?, int?)[] { ("a", 0), ("b", 9) }));
    }

    [Test]
    public void Keys_no_path_can_reach_have_no_page()
    {
        using var harness = new RenderHarness();
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;
        var data = new JsonObject
        {
            ["inventory"] = new JsonArray(
                new JsonObject { ["slug"] = "" },
                new JsonObject { ["slug"] = "." },
                new JsonObject { ["slug"] = ".." },
                new JsonObject { ["slug"] = "lone \ud800 surrogate" },
                new JsonObject { ["slug"] = "...", ["model"] = "Three dots are a name" }),
        };

        Assert.That(RecordPages(theme, data).Select(p => p.Path), Is.EqualTo(new[] { "/vehicle/..." }));
    }

    // A key that isn't valid UTF-16: "\ud800" in JSON parses, but can't be read as a .NET string without failing.
    private const string LoneSurrogateKeyData = """
        { "inventory": [
            { "slug": "\ud800", "model": "Broken" },
            { "slug": "b", "model": "Valid", "price": 1 } ] }
        """;

    [Test]
    public void A_parsed_key_with_a_lone_surrogate_has_no_page_and_the_records_after_it_do()
    {
        using var harness = new RenderHarness();
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;
        var data = DataLoader.Parse(LoneSurrogateKeyData).Data!;

        var pages = ThemePages.List(theme, data);

        Assert.That(RecordPages(theme, data).Select(p => (p.Key, p.RecordIndex)), Is.EqualTo(new (string?, int?)[] { ("b", 1) }));
        Assert.That(pages.Select(p => p.Path), Is.EqualTo(new[] { "/", "/vehicle/b" }));
    }

    [Test]
    public async Task A_parsed_key_with_a_lone_surrogate_does_not_stop_a_later_record_rendering()
    {
        using var harness = new RenderHarness();
        var check = ThemeCheck.Run(harness.Theme.Root);
        var site = SiteResolver.Resolve(check.Theme!, SiteConfig.Empty, sectionIds: check.Renderer!.SectionIds).Site;
        var data = DataLoader.Parse(LoneSurrogateKeyData).Data!;

        var result = await check.Renderer.RenderAsync("vehicle", site, data, "b");

        Assert.That(result.Problems, Is.Empty);
        Assert.That(result.Html, Does.Contain("Valid $1"));
    }

    [Test]
    public async Task Every_listed_path_matches_back_to_its_page_and_renders_its_record()
    {
        using var harness = new RenderHarness();
        var check = ThemeCheck.Run(harness.Theme.Root);
        var theme = check.Theme!;
        string[] keys =
        [
            "plain", "a b", "a/b", "a\\b", "100%", "%2F", "?q=1#top", "a+b", "ü-münchen", "car 🚗", "tab\there", "C:", "nul\0",
            "assets", " ", "-", "~x", "[1]", "@:", "'\"<>",
        ];
        var data = new JsonObject
        {
            ["inventory"] = new JsonArray(keys.Select((key, i) => (JsonNode)new JsonObject { ["slug"] = key, ["model"] = $"Model{i}" }).ToArray()),
        };
        var site = SiteResolver.Resolve(theme, SiteConfig.Empty, sectionIds: check.Renderer!.SectionIds).Site;

        var pages = ThemePages.List(theme, data);

        Assert.That(RecordPages(theme, data).Select(p => p.Key), Is.EqualTo(keys));
        foreach (var page in pages)
        {
            var request = ThemeRoutes.Match(page.Path, theme);
            Assert.That((request.Kind, request.Layout, request.Key), Is.EqualTo((ThemeRequestKind.Page, page.Layout, page.Key)), page.Path);

            var result = await check.Renderer.RenderAsync(page.Layout, site, data, page.Key);
            Assert.That(result.Problems, Is.Empty, page.Path);
            if (page.RecordIndex is { } index)
            {
                Assert.That(result.Html, Does.Contain($"Model{index} "), page.Path);
            }
        }
    }

    [Test]
    public void The_data_is_not_changed()
    {
        using var harness = new RenderHarness();
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;
        var data = RenderHarness.Inventory();
        var before = data.ToJsonString();

        ThemePages.List(theme, data);

        Assert.That(data.ToJsonString(), Is.EqualTo(before));
    }

    private static IEnumerable<ThemePage> RecordPages(Theme theme, JsonObject data) =>
        ThemePages.List(theme, data).Where(p => p.RecordIndex is not null);
}
