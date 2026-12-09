using System.Reflection;
using System.Text.RegularExpressions;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary><c>templates/starter</c> and <c>opervia-theme init</c> (slice 6).</summary>
public class StarterThemeTests
{
    private static readonly string RepoRoot = typeof(StarterThemeTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "RepoRoot").Value!;

    private static string Starter => Path.Combine(RepoRoot, "templates", "starter");

    private static Dictionary<string, byte[]> FilesUnder(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllBytes);

    private static async Task<RenderResult> RenderStarterAsync(string layout, string? key = null)
    {
        var check = ThemeCheck.Run(Starter, TestEngine.Instance);
        var site = SiteResolver.Resolve(check.Theme!, SiteLoader.Load(Path.Combine(Starter, "site.json")).Site!, sectionIds: check.Renderer!.SectionIds);
        Assert.That(site.Problems, Is.Empty, "the sample site.json should be valid for the starter");
        return await check.Renderer!.RenderAsync(layout, site.Site, DataLoader.Load(Path.Combine(Starter, "data.json")).Data!, key);
    }

    // The starter itself

    [Test]
    public void Starter_is_valid()
    {
        Assert.That(ThemeCheck.Run(Starter, TestEngine.Instance).Problems, Is.Empty);
    }

    [Test]
    public async Task Starter_home_renders_its_sample_site_and_data()
    {
        var html = (await RenderStarterAsync("home")).Html;

        Assert.That(html, Does.Contain("--color-primary:#0055AA;"), "site token");
        Assert.That(html, Does.Contain("hero--full-bleed").And.Contain("<h1>Spring sale</h1>"), "site section values");
        Assert.That(html, Does.Contain("<link rel=\"stylesheet\" href=\"/assets/theme.css\">"));
        Assert.That(Regex.Matches(html!, "<article class=\"card\">").Count, Is.EqualTo(3));
        Assert.That(html, Does.Contain("href=\"/vehicle/2024-example-suv\"").And.Contain("$18,750.50"));
    }

    [Test]
    public async Task Starter_vehicle_renders_one_record()
    {
        var html = (await RenderStarterAsync("vehicle", "2023-example-sedan")).Html;

        Assert.That(html, Does.Contain("<h1>2023 Example Sedan</h1>").And.Contain("$24,500").And.Contain("28,900 miles"));
    }

    // The starter shows the v1 additions (decision 0003): a richtext field, a list field and section ids.

    [Test]
    public async Task Starter_hero_intro_is_richtext()
    {
        var html = (await RenderStarterAsync("home")).Html;

        Assert.That(html, Does.Contain("<div class=\"hero__intro\"><p>Up to <strong>$2,000 off</strong> selected SUVs.</p><p><a href=\"/#offers\">See the offers</a></p></div>"));
    }

    [Test]
    public async Task Starter_nav_is_a_list_placed_twice_with_section_ids()
    {
        var html = (await RenderStarterAsync("home")).Html!;
        var navs = Regex.Matches(html, "<nav class=\"site-nav site-nav--(\\w+)\">(.*?)</nav>", RegexOptions.Singleline);
        string Links(Match nav) => string.Join(" ", Regex.Matches(nav.Groups[2].Value, "<a href=\"([^\"]*)\">([^<]*)</a>").Select(m => $"{m.Groups[2].Value}={m.Groups[1].Value}"));

        Assert.That(navs.Select(n => n.Groups[1].Value), Is.EqualTo(new[] { "bar", "stacked" }));
        Assert.That(Links(navs[0]), Is.EqualTo("Inventory=/ Offers=/#offers Contact=mailto:sales@example.com"), "site sections.main-nav");
        Assert.That(Links(navs[1]), Is.EqualTo("Home=/ Call us=tel:&#x2B;15550100"), "theme defaults.footer-nav");
    }

    [Test]
    public async Task Starter_nav_without_site_values_uses_the_component_defaults_in_theme_json()
    {
        var check = ThemeCheck.Run(Starter, TestEngine.Instance);
        var site = SiteResolver.Resolve(check.Theme!, SiteLoader.Load(Path.Combine(Starter, "site.json")).Site! with { Sections = new Dictionary<string, SectionValues>() }, sectionIds: check.Renderer!.SectionIds);
        var html = (await check.Renderer!.RenderAsync("vehicle", site.Site, DataLoader.Load(Path.Combine(Starter, "data.json")).Data!, "2023-example-sedan")).Html!;

        Assert.That(html, Does.Contain("<nav class=\"site-nav site-nav--bar\">").And.Contain("<a href=\"mailto:sales@example.com\">Contact</a>"), "defaults.site-nav");
        Assert.That(html, Does.Contain("<nav class=\"site-nav site-nav--stacked\">"), "defaults.footer-nav");
    }

    [TestCase("home", null)]
    [TestCase("vehicle", "2023-example-sedan")]
    public async Task Starter_writes_no_empty_links_when_site_links_are_refused(string layout, string? key)
    {
        // Every link and image URL the site can set, made unsafe. Refused values fall back to theme values or are left
        // out; either way no element may be written with an empty href or src.
        var check = ThemeCheck.Run(Starter, TestEngine.Instance);
        var siteFile = SiteLoader.Parse("""
            {
              "brand": { "logo": { "url": "javascript:alert(1)", "alt": "Example Motors", "width": 160, "height": 40 } },
              "sections": {
                "hero": { "fields": { "cta_link": "javascript:alert(1)", "image": { "url": "javascript:alert(1)", "alt": "Example", "width": 10, "height": 10 } } },
                "main-nav": { "fields": { "links": [ { "label": "Inventory", "url": "/" }, { "label": "Bad", "url": "javascript:alert(1)" }, { "label": "No link" }, { "label": "Contact", "url": "mailto:sales@example.com" } ] } }
              }
            }
            """).Site!;
        var site = SiteResolver.Resolve(check.Theme!, siteFile, sectionIds: check.Renderer!.SectionIds);
        var html = (await check.Renderer!.RenderAsync(layout, site.Site, DataLoader.Load(Path.Combine(Starter, "data.json")).Data!, key)).Html!;

        Assert.That(site.Problems.Select(p => p.Code), Does.Contain(ProblemCodes.SiteInvalidLink));
        Assert.That(html, Does.Not.Contain("javascript:"));
        Assert.That(Regex.Matches(html, "(?:href|src)=\"\\s*\"").Select(m => m.Value), Is.Empty, "empty href or src");
        var nav = Regex.Match(html, "<nav class=\"site-nav site-nav--bar\">(.*?)</nav>", RegexOptions.Singleline).Groups[1].Value;
        Assert.That(Regex.Matches(nav, "<li>.*?</li>", RegexOptions.Singleline).Select(m => Regex.Replace(m.Value, "\\s+", " ")),
            Is.EqualTo(new[] { "<li><a href=\"/\">Inventory</a></li>", "<li><a href=\"mailto:sales@example.com\">Contact</a></li>" }),
            "items whose link was refused or missing are skipped");
    }

    [Test]
    public void Starter_uses_only_generic_sample_content()
    {
        // AGENTS.md §2.2: sample names are generic ("Example …", example.com).
        var text = string.Join("\n", Directory.EnumerateFiles(Starter, "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        var samples = File.ReadAllText(Path.Combine(Starter, "site.json")) + File.ReadAllText(Path.Combine(Starter, "data.json"));
        var names = Regex.Matches(samples, @"""(?:make|alt)"":\s*""([^""]+)""").Select(m => m.Groups[1].Value).Distinct();
        Assert.That(names, Is.Not.Empty.And.All.StartsWith("Example"));
        Assert.That(Regex.Matches(text, @"https?://(?!www\.w3\.org/)[^\s""']+").Select(m => m.Value), Is.All.Contains("example."));
    }

    // init

    [Test]
    public async Task Init_then_validate_exits_0()
    {
        using var folder = new TempTheme();
        var target = Path.Combine(folder.Root, "my-theme");

        var init = await CliRunner.RunAsync("init", target);
        var validate = await CliRunner.RunAsync("validate", target);

        Assert.That(init.ExitCode, Is.EqualTo(0), init.Stderr);
        Assert.That(init.Stdout, Does.StartWith($"Created a starter theme in {target}"));
        Assert.That((validate.ExitCode, validate.Stdout), Is.EqualTo((0, "")));
    }

    [Test]
    public async Task Init_writes_exactly_the_starter_files_byte_for_byte()
    {
        using var folder = new TempTheme();
        var target = Path.Combine(folder.Root, "copy");

        await CliRunner.RunAsync("init", target);

        var expected = FilesUnder(Starter);
        var actual = FilesUnder(target);
        Assert.That(actual.Keys, Is.EquivalentTo(expected.Keys));
        Assert.That(actual.Where(f => !f.Value.SequenceEqual(expected[f.Key])).Select(f => f.Key), Is.Empty, "files that differ");
    }

    [Test]
    public async Task Init_into_an_existing_empty_folder_works()
    {
        using var folder = new TempTheme();

        var run = await CliRunner.RunAsync("init", folder.Root);

        Assert.That(run.ExitCode, Is.EqualTo(0));
        Assert.That(File.Exists(Path.Combine(folder.Root, "theme.json")), Is.True);
    }

    [Test]
    public async Task Init_never_writes_into_a_folder_that_is_not_empty()
    {
        using var folder = new TempTheme().With("notes.txt", "mine");

        var run = await CliRunner.RunAsync("init", folder.Root);

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((2, "")));
        Assert.That(run.StderrLines[0], Does.Contain("is not empty"));
        Assert.That(Directory.EnumerateFileSystemEntries(folder.Root).Select(Path.GetFileName), Is.EqualTo(new[] { "notes.txt" }));
    }

    [Test]
    public async Task Init_refuses_a_file()
    {
        using var folder = new TempTheme().With("theme.txt", "x");

        var run = await CliRunner.RunAsync("init", Path.Combine(folder.Root, "theme.txt"));

        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.StderrLines[0], Does.Contain("is a file"));
    }

    [Test]
    public async Task Init_needs_a_folder()
    {
        var run = await CliRunner.RunAsync("init");
        Assert.That(run.ExitCode, Is.EqualTo(2));
        Assert.That(run.StderrLines[0], Does.Contain("needs a folder"));
    }

    [Test]
    public async Task Init_then_render_with_the_sample_files_exits_0()
    {
        using var folder = new TempTheme();
        var target = Path.Combine(folder.Root, "my-theme");
        await CliRunner.RunAsync("init", target);

        var run = await CliRunner.RunAsync("render", target, "--layout", "home", "--site", Path.Combine(target, "site.json"), "--data", Path.Combine(target, "data.json"));

        Assert.That((run.ExitCode, run.Stderr), Is.EqualTo((0, "")));
        Assert.That(run.Stdout, Does.StartWith("<!doctype html>").And.Contain("Spring sale"));
    }
}
