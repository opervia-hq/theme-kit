using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// A valid theme on disk that tests change one file at a time, then load, validate, compile, resolve and render.
/// </summary>
internal sealed class RenderHarness : IDisposable
{
    public const string Manifest = """
        { "formatVersion": 1, "name": "t", "version": "0.1.0",
          "tokens": {
            "color.primary": { "type": "color", "default": "#C8102E" },
            "density": { "type": "choice", "options": ["compact", "comfortable"], "default": "comfortable" }
          },
          "brand": { "tagline": { "type": "text" } },
          "defaults": { "hero": { "fields": { "headline": "Theme headline" } } } }
        """;

    public const string HeroSchema = """
        { "name": "hero", "variants": ["split", "full-bleed"],
          "fields": { "headline": { "type": "text", "default": "Schema headline" }, "cta": { "type": "text", "default": "Browse" } } }
        """;

    public TempTheme Theme { get; } = new TempTheme()
        .With("theme.json", Manifest)
        .With("components/hero/hero.schema.json", HeroSchema)
        .With("data/inventory.schema.json", InventorySchema)
        .With("components/hero/hero.liquid", """<h1 class="{{ variant }}">{{ fields.headline }}</h1><a>{{ fields.cta }}</a>""")
        .With("snippets/card.liquid", "<p>{{ record.model }}|{{ record.price | money }}</p>")
        .With("layouts/home.liquid", """
            ---
            { "data": { "source": "inventory", "mode": "list", "pageSize": 2 } }
            ---
            {% theme_styles %}{% section "hero" %}{% for record in records %}{% render "card", record: record %}{% endfor %}
            """)
        .With("layouts/vehicle.liquid", """
            ---
            { "data": { "source": "inventory", "mode": "record", "key": "slug" } }
            ---
            <h2>{{ record.model }} {{ record.price | money }}</h2>
            """);

    /// <summary>The schema for <see cref="Inventory"/>, so the harness's layouts read a described list (decision 0006).</summary>
    public const string InventorySchema = """
        { "name": "inventory", "key": "slug",
          "fields": { "slug": { "type": "text", "required": true }, "model": { "type": "text" }, "price": { "type": "number" },
                      "link": { "type": "text" }, "photo": { "type": "text" }, "scheme": { "type": "text" },
                      "other": { "type": "text" }, "color": { "type": "text" } } }
        """;

    public static JsonObject Inventory() => JsonNode.Parse("""
        { "inventory": [
            { "slug": "a", "model": "Alpha", "price": 32990 },
            { "slug": "b", "model": "Beta", "price": 19.5 },
            { "slug": "c", "model": "Gamma", "price": 1000 } ] }
        """)!.AsObject();

    private const string HeroSchemaPath = "components/hero/hero.schema.json";

    /// <summary>Whether <c>theme.json</c> is still the harness's own <see cref="Manifest"/>.</summary>
    private bool ownManifest = true;

    public RenderHarness With(string path, string content)
    {
        Theme.With(path, content);
        if (path == "theme.json")
        {
            ownManifest = false;
        }
        else if (path == HeroSchemaPath && ownManifest)
        {
            KeepOwnDefaultsValid(content);
        }

        return this;
    }

    /// <summary>
    /// The harness's <c>defaults.hero.fields.headline</c> is only valid while hero declares <c>headline</c>: a test that
    /// swaps in a hero schema without it gets the manifest without that default, so the theme stays free of
    /// <c>defaults.unknown_field</c>. A test that writes its own <c>theme.json</c> is left as it is.
    /// </summary>
    private void KeepOwnDefaultsValid(string heroSchema)
    {
        JsonNode? schema;
        try
        {
            schema = JsonNode.Parse(heroSchema);
        }
        catch (System.Text.Json.JsonException)
        {
            return; // An unreadable schema is the test's subject; the validator skips defaults for it.
        }

        var declaresHeadline = schema?["fields"] is JsonObject fields && fields.ContainsKey("headline");
        if (!declaresHeadline)
        {
            var manifest = JsonNode.Parse(Manifest)!.AsObject();
            manifest.Remove("defaults");
            Theme.With("theme.json", manifest.ToJsonString());
        }
    }

    /// <summary>Adds <c>layouts/t.liquid</c> with no front matter.</summary>
    public RenderHarness WithLayout(string body) => With("layouts/t.liquid", body);

    public Theme Load()
    {
        var result = ThemeLoader.Load(Theme.Root);
        Assert.That(ThemeValidator.Validate(result), Is.Empty, "the test theme should be valid");
        return result.Theme!;
    }

    private readonly HashSet<string> allowed = new(StringComparer.Ordinal);

    /// <summary>Lets <see cref="Compile"/> accept problems with this code, for a test that causes them on purpose.</summary>
    public RenderHarness Allowing(string code)
    {
        allowed.Add(code);
        return this;
    }

    public ThemeRenderer Compile(RenderLimits? limits = null)
    {
        var compiled = ThemeRenderer.Compile(Load(), limits is null ? TestEngine.Instance : TemplateEngine.Create(limits));
        Assert.That(compiled.Problems.Where(p => !allowed.Contains(p.Code)), Is.Empty, "the test theme should compile");
        return compiled.Renderer!;
    }

    /// <summary>Compile problems for the theme as it is now.</summary>
    public IReadOnlyList<Problem> CompileProblems() => ThemeRenderer.Compile(Load(), TestEngine.Instance).Problems;

    public ResolvedSite Site(string siteJson = "{}")
    {
        var theme = Load();
        var sectionIds = ThemeRenderer.Compile(theme, TestEngine.Instance).Renderer?.SectionIds;
        var resolution = SiteResolver.Resolve(theme, SiteLoader.Parse(siteJson).Site!, sectionIds: sectionIds);
        Assert.That(resolution.Problems, Is.Empty, "the test site should be valid");
        return resolution.Site;
    }

    public Task<RenderResult> RenderAsync(string layout = "t", string siteJson = "{}", JsonObject? data = null, string? recordKey = null, RenderLimits? limits = null) =>
        Compile(limits).RenderAsync(layout, Site(siteJson), data ?? Inventory(), recordKey);

    /// <summary>Renders and asserts success.</summary>
    public async Task<string> RenderHtmlAsync(string layout = "t", string siteJson = "{}", JsonObject? data = null, string? recordKey = null)
    {
        var result = await RenderAsync(layout, siteJson, data, recordKey);
        Assert.That(result.Problems, Is.Empty, "the render should succeed");
        return result.Html!;
    }

    public void Dispose() => Theme.Dispose();
}
