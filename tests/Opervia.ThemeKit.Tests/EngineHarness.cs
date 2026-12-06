using System.Text.Json.Nodes;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>Drives an <see cref="ITemplateEngine"/> through its interface only, so the same tests hold for any engine.</summary>
internal sealed class EngineHarness(ITemplateEngine engine)
{
    public EngineHarness(RenderLimits? limits = null)
        : this(limits is null ? TemplateEngine.Default : TemplateEngine.Create(limits))
    {
    }

    public ITemplateEngine Engine { get; } = engine;

    public Dictionary<string, ICompiledTemplate> Partials { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, SectionContent> Sections { get; } = new(StringComparer.Ordinal);

    public string Styles { get; set; } = "";

    public string? SiteUrl { get; set; }

    public ICompiledTemplate Compile(string text, string path = "layouts/t.liquid", int firstLine = 1)
    {
        var result = Engine.Compile(new TemplateSource(path, text, firstLine));
        Assert.That(result.Problems, Is.Empty, $"{path} should compile");
        return result.Template!;
    }

    public EngineHarness WithPartial(string name, string text)
    {
        Partials[name] = Compile(text, $"snippets/{name}.liquid");
        return this;
    }

    /// <param name="id">The placement id this content is for; null for the component's own content.</param>
    public EngineHarness WithSection(string name, string text, string variant = "default", JsonObject? fields = null, string? id = null)
    {
        Sections[Key(name, id)] = new SectionContent(Compile(text, $"components/{name}/{name}.liquid"), variant, fields ?? new JsonObject());
        return this;
    }

    /// <summary>The content for an id when there is some, otherwise the component's, as <c>ThemeRenderer</c> does.</summary>
    private SectionContent? Section(string name, string? id) =>
        (id is null ? null : Sections.GetValueOrDefault(Key(name, id))) ?? Sections.GetValueOrDefault(name);

    private static string Key(string name, string? id) => id is null ? name : $"{name}#{id}";

    public Task<RenderResult> RenderAsync(string text, JsonObject? model = null, CancellationToken cancellationToken = default) =>
        RenderAsync(Compile(text), model, cancellationToken);

    public Task<RenderResult> RenderAsync(ICompiledTemplate template, JsonObject? model = null, CancellationToken cancellationToken = default) =>
        Engine.RenderAsync(
            new TemplateRenderRequest(template, model ?? new JsonObject(), Partials, Section, Styles, SiteUrl),
            cancellationToken);

    public async Task<string> RenderHtmlAsync(string text, JsonObject? model = null)
    {
        var result = await RenderAsync(text, model);
        Assert.That(result.Problems, Is.Empty, "the render should succeed");
        return result.Html!;
    }
}
