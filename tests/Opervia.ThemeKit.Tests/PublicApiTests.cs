using System.Reflection;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// The public API is small on purpose: <see cref="ThemeCheck.Run(string, RenderLimits?)"/>, <see cref="SiteLoader"/>,
/// <see cref="SiteResolver.Resolve"/>, <see cref="DataLoader"/>, <see cref="ThemeRenderer.RenderAsync"/>, their result
/// types, <see cref="Problem"/>, <see cref="ProblemSeverity"/>, <see cref="ProblemCodes"/> and <see cref="RenderLimits"/>.
/// Everything else is internal, shared with the CLI, the MCP server and these tests only.
/// </summary>
public class PublicApiTests
{
    private static readonly string[] FormatTypes =
    [
        nameof(DataLoader), nameof(DataLoadResult),
        nameof(Problem), nameof(ProblemCodes), nameof(ProblemSeverity),
        nameof(ResolvedSection), nameof(ResolvedSite), nameof(SiteResolution), nameof(SiteResolver),
        nameof(SectionValues), nameof(SiteConfig), nameof(SiteLoader), nameof(SiteLoadResult),
        nameof(Theme),
    ];

    private static readonly string[] RenderingTypes =
    [
        nameof(RenderLimits), nameof(RenderNotFoundException), nameof(RenderResult),
        nameof(ThemeCheck), nameof(ThemeCheckResult), nameof(ThemeRenderer),
    ];

    [Test]
    public void Format_exports_only_the_public_api()
    {
        Assert.That(typeof(Problem).Assembly.GetExportedTypes().Select(t => t.Name), Is.EquivalentTo(FormatTypes));
    }

    [Test]
    public void Rendering_exports_only_the_public_api()
    {
        Assert.That(typeof(ThemeRenderer).Assembly.GetExportedTypes().Select(t => t.Name), Is.EquivalentTo(RenderingTypes));
    }

    [Test]
    public void Theme_is_a_handle_with_no_public_contents()
    {
        // A host passes it from ThemeCheck.Run to SiteResolver.Resolve; what's inside may change freely.
        var members = typeof(Theme).GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => m is PropertyInfo or FieldInfo or ConstructorInfo)
            .Select(m => m.Name);
        Assert.That(members, Is.Empty);
    }

    [Test]
    public void The_renderer_exposes_rendering_and_section_ids_only()
    {
        var members = typeof(ThemeRenderer).GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => m is not MethodInfo { IsSpecialName: true })
            .Select(m => m.Name);
        Assert.That(members, Is.EquivalentTo(new[] { nameof(ThemeRenderer.RenderAsync), nameof(ThemeRenderer.SectionIds) }));
    }

    [Test]
    public void The_check_takes_limits_not_an_engine()
    {
        var run = typeof(ThemeCheck).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name == nameof(ThemeCheck.Run)).ToList();

        Assert.That(run, Has.Count.EqualTo(1));
        Assert.That(run[0].GetParameters().Select(p => p.ParameterType), Is.EqualTo(new[] { typeof(string), typeof(RenderLimits) }));
    }

    [Test]
    public async Task A_host_can_check_resolve_and_render_through_the_public_api_alone()
    {
        // The whole host path, as AGENTS.md §5.6 describes it, with limits from the public RenderLimits.
        using var harness = new RenderHarness();

        var check = ThemeCheck.Run(harness.Theme.Root, RenderLimits.Default with { Timeout = TimeSpan.FromSeconds(30) });
        var site = SiteResolver.Resolve(check.Theme!, SiteConfig.Empty, sectionIds: check.Renderer!.SectionIds).Site with { Url = "https://www.example.com" };
        var data = DataLoader.Parse("""{ "inventory": [ { "slug": "a", "model": "Alpha", "price": 1 } ] }""").Data!;
        var result = await check.Renderer.RenderAsync("vehicle", site, data, "a");

        Assert.That(result.Problems, Is.Empty);
        Assert.That(result.Html, Does.Contain("Alpha $1"));
    }
}
