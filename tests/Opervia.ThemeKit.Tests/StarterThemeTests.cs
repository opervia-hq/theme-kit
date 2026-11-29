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
        var check = ThemeCheck.Run(Starter);
        var site = SiteResolver.Resolve(check.Theme!, SiteLoader.Load(Path.Combine(Starter, "site.json")).Site!);
        Assert.That(site.Problems, Is.Empty, "the sample site.json should be valid for the starter");
        return await check.Renderer!.RenderAsync(layout, site.Site, DataLoader.Load(Path.Combine(Starter, "data.json")).Data!, key);
    }

    // The starter itself

    [Test]
    public void Starter_is_valid()
    {
        Assert.That(ThemeCheck.Run(Starter).Problems, Is.Empty);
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
