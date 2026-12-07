using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

/// <summary><c>opervia-theme package</c> and <see cref="ThemePackage"/> (decision 0005).</summary>
public class PackageTests
{
    private const int Ok = 0, Problems = 1, Usage = 2;

    private static string Fixture => Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "basic-theme");

    /// <summary>The fixture theme, copied into a temp folder so a test can add to it.</summary>
    private static TempTheme CopyOfFixture()
    {
        var theme = new TempTheme();
        foreach (var file in Directory.EnumerateFiles(Fixture, "*", SearchOption.AllDirectories))
        {
            theme.With(Path.GetRelativePath(Fixture, file).Replace('\\', '/'), File.ReadAllText(file));
        }

        return theme;
    }

    private static string OutFolder(TempTheme theme, string name = "out") => Path.Combine(theme.Root, "..", Path.GetFileName(theme.Root) + "-" + name);

    private static async Task<(CliRun Run, string? Package)> PackageAsync(TempTheme theme, string name = "out")
    {
        var folder = OutFolder(theme, name);
        var run = await CliRunner.RunAsync("package", theme.Root, "--out", folder);
        var files = Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
        return (run, files.SingleOrDefault());
    }

    private static List<string> EntryNames(string package)
    {
        using var zip = ZipFile.OpenRead(package);
        return zip.Entries.Select(e => e.FullName).ToList();
    }

    // Writing

    [Test]
    public async Task Package_prints_its_path_size_and_sha256()
    {
        using var theme = CopyOfFixture();
        var (run, package) = await PackageAsync(theme);

        Assert.That(run.ExitCode, Is.EqualTo(Ok), run.Stderr);
        Assert.That(Path.GetFileName(package), Is.EqualTo("basic-0.1.0.optheme"));
        var bytes = File.ReadAllBytes(package!);
        Assert.That(run.StdoutLines, Is.EqualTo(new[]
        {
            Path.Combine(OutFolder(theme), "basic-0.1.0.optheme"),
            $"size: {bytes.Length} bytes",
            $"sha256: {Convert.ToHexStringLower(SHA256.HashData(bytes))}",
        }));
    }

    [Test]
    public async Task Package_is_byte_identical_every_time()
    {
        using var theme = CopyOfFixture();
        var (first, one) = await PackageAsync(theme, "one");

        // Nothing but the content may matter: not timestamps, not the order the OS lists files in.
        foreach (var file in Directory.EnumerateFiles(theme.Root, "*", SearchOption.AllDirectories))
        {
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-3));
        }

        var (second, two) = await PackageAsync(theme, "two");

        Assert.That((first.ExitCode, second.ExitCode), Is.EqualTo((Ok, Ok)));
        Assert.That(File.ReadAllBytes(two!), Is.EqualTo(File.ReadAllBytes(one!)));
    }

    [Test]
    public async Task Package_holds_only_the_files_the_format_defines()
    {
        using var theme = CopyOfFixture()
            .With("README.md", "# Theme")
            .With("site.json", "{}")
            .With("data.json", "{}")
            .With("data-edge.json", "{}")
            .With("dev/site.json", "{}")
            .With("dev/sites/brand.json", "{}")
            .With(".gitignore", "bin/")
            .With("notes.liquid", "not a layout")
            .With("layouts/README.md", "notes")
            .With("layouts/drafts/old.liquid", "nested, so not a layout")
            .With("snippets/card.liquid.bak", "backup")
            .With("components/hero/README.md", "notes")
            .With("components/hero/extra.liquid", "not the component's template")
            .With("assets/img/logo.svg", "<svg/>")
            .With("assets/fonts/LICENSE.txt", "OFL")
            .With("data/sample.json", "{}")
            .With("data/nested/other.schema.json", "{}")
            .With("data/README.md", "notes");

        var (run, package) = await PackageAsync(theme);

        Assert.That(run.ExitCode, Is.EqualTo(Ok), run.Stderr);
        Assert.That(EntryNames(package!), Is.EqualTo(new[]
        {
            "assets/fonts/LICENSE.txt",
            "assets/img/logo.svg",
            "assets/theme.css",
            "components/hero/hero.liquid",
            "components/hero/hero.schema.json",
            "data/inventory.schema.json",
            "layouts/home.liquid",
            "package.json",
            "snippets/vehicle-card.liquid",
            "theme.json",
        }));
    }

    [Test]
    public async Task Package_json_lists_every_other_entry_with_its_sha256()
    {
        using var theme = CopyOfFixture();
        var (_, package) = await PackageAsync(theme);

        using var zip = ZipFile.OpenRead(package!);
        using var reader = new StreamReader(zip.GetEntry(ThemePackage.ManifestFileName)!.Open());
        var text = reader.ReadToEnd();
        var manifest = JsonNode.Parse(text)!.AsObject();

        Assert.That(text, Does.StartWith("{\n  \"packageVersion\": 1,\n").And.EndWith("}\n"), "two-space indents, \\n line ends, final newline");
        Assert.That(text, Does.Not.Contain("\r"));
        Assert.That(text, Does.Not.Contain("\\u"), "only what JSON requires is escaped: base64 '+' and '/' are written as they are");
        Assert.That(manifest.Select(p => p.Key), Is.EqualTo(new[] { "packageVersion", "name", "version", "formatVersion", "themeKit", "files" }));
        Assert.That(((string)manifest["name"]!, (string)manifest["version"]!, (int)manifest["formatVersion"]!), Is.EqualTo(("basic", "0.1.0", 1)));
        Assert.That((string)manifest["themeKit"]!, Does.Match(@"^\d+\.\d+\.\d+"));

        var files = manifest["files"]!.AsObject();
        var others = zip.Entries.Where(e => e.FullName != ThemePackage.ManifestFileName).ToList();
        Assert.That(files.Select(f => f.Key), Is.EqualTo(others.Select(e => e.FullName)), "every other entry, sorted by path; not package.json itself");
        foreach (var entry in others)
        {
            using var stream = entry.Open();
            Assert.That((string)files[entry.FullName]!, Is.EqualTo("sha256-" + Convert.ToBase64String(SHA256.HashData(stream))), entry.FullName);
        }
    }

    [Test]
    public async Task Package_entries_are_sorted_stored_dated_1980_and_without_attributes()
    {
        using var theme = CopyOfFixture();
        var (_, package) = await PackageAsync(theme);

        using var zip = ZipFile.OpenRead(package!);
        Assert.That(zip.Entries.Select(e => e.FullName), Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
        Assert.Multiple(() =>
        {
            foreach (var entry in zip.Entries)
            {
                Assert.That(entry.CompressedLength, Is.EqualTo(entry.Length), $"{entry.FullName} is stored");
                Assert.That(entry.LastWriteTime.DateTime, Is.EqualTo(new DateTime(1980, 1, 1)), entry.FullName);
                Assert.That(entry.ExternalAttributes, Is.Zero, entry.FullName);
            }
        });
    }

    [Test]
    public async Task Package_with_only_warnings_is_written_and_prints_them()
    {
        using var theme = CopyOfFixture().With("snippets/link.liquid", "<a href=\"{{ record.link }}\">");
        var (run, package) = await PackageAsync(theme);

        Assert.That(run.ExitCode, Is.EqualTo(Ok));
        Assert.That(package, Is.Not.Null.And.Matches<string>(File.Exists));
        Assert.That(run.StderrLines, Has.Some.StartsWith("snippets/link.liquid:1: template.unsafe_url: warning:"));
    }

    // Refusing

    [Test]
    public async Task Invalid_theme_writes_nothing_and_exits_1()
    {
        using var theme = CopyOfFixture().With("snippets/broken.liquid", "{% if %}");
        var (run, package) = await PackageAsync(theme);

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Problems, "")));
        Assert.That(package, Is.Null);
        Assert.That(Directory.Exists(OutFolder(theme)), Is.False, "not even the --out folder is created");
        Assert.That(run.StderrLines, Has.Some.StartsWith("snippets/broken.liquid:1: template.parse_error:"));
        Assert.That(run.StderrLines.Last(), Does.EndWith("no package written"));
    }

    [Test]
    public async Task A_link_in_the_theme_is_refused_and_nothing_is_written()
    {
        using var outside = new TempTheme().With("secret.txt", "not part of the theme");
        using var theme = CopyOfFixture();
        CreateDirectoryLink(Path.Combine(theme.Root, "assets", "shared"), outside.Root);

        var (run, package) = await PackageAsync(theme);

        Assert.That(run.ExitCode, Is.EqualTo(Problems));
        Assert.That(package, Is.Null);
        Assert.That(run.StderrLines, Has.Some.StartsWith("assets/shared: package.unsafe_path:"));
    }

    [Test]
    public void Reading_a_folder_never_follows_a_link()
    {
        using var outside = new TempTheme().With("secret.txt", "not part of the theme");
        using var theme = CopyOfFixture();
        CreateDirectoryLink(Path.Combine(theme.Root, "assets", "shared"), outside.Root);

        var read = ThemeFiles.FromFolder(theme.Root);

        Assert.That(read.Files.Paths, Has.None.Contains("secret"));
        Assert.That(read.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("assets/shared", ProblemCodes.PackageUnsafePath) }));
    }

    [TestCase("theme.json", true)]
    [TestCase("assets/img/a b.png", true)]
    [TestCase("assets/caf\u00e9.svg", true)]
    [TestCase("..", false)]
    [TestCase("../theme.json", false)]
    [TestCase("assets/../../x", false)]
    [TestCase("assets/..", false)]
    [TestCase("./theme.json", false)]
    [TestCase("assets/./a.png", false)]
    [TestCase("/etc/passwd", false)]
    [TestCase("C:/x", false)]
    [TestCase("assets\\a.png", false)]
    [TestCase("assets//a.png", false)]
    [TestCase("assets/", false)]
    [TestCase("", false)]
    [TestCase("assets/a\u0000.png", false)]
    public void Package_paths_are_relative_with_no_dot_segments(string path, bool safe)
    {
        Assert.That(ThemePackage.IsSafePath(path), Is.EqualTo(safe));
    }

    [Test]
    public void A_dot_dot_path_can_never_be_packaged()
    {
        Assert.Throws<ArgumentException>(() => new ThemeFiles([new("../outside.liquid", [1])]));
        Assert.Throws<ArgumentException>(() => new ThemeFiles([new("assets/../../x", [1])]));
    }

    [Test]
    public void A_theme_can_not_bring_its_own_package_json()
    {
        var files = new ThemeFiles([new("package.json", [1]), new("theme.json", [1])]);
        Assert.Throws<ArgumentException>(() => ThemePackage.Create(new ThemeManifest { Name = "t", Version = "1" }, files, "1.0.0"));
    }

    [TestCase("automobile", "1.2.0", "automobile-1.2.0.optheme")]
    [TestCase("../My Theme", "1.0/2", "My-Theme-1.0-2.optheme")]
    [TestCase("caf\u00e9", "1.0.0", "caf--1.0.0.optheme")]
    [TestCase("...", "1", "theme-1.optheme")]
    public void Package_file_name_comes_from_theme_json_and_is_a_plain_name(string name, string version, string expected)
    {
        Assert.That(ThemePackage.FileName(new ThemeManifest { Name = name, Version = version }), Is.EqualTo(expected));
    }

    [Test]
    public void The_same_files_give_the_same_bytes_whatever_order_they_come_in()
    {
        var manifest = new ThemeManifest { FormatVersion = 1, Name = "t", Version = "1.0.0" };
        var a = new ThemeFiles([new("theme.json", [1, 2]), new("layouts/home.liquid", [3]), new("assets/a.css", [4])]);
        var b = new ThemeFiles([new("assets/a.css", [4]), new("theme.json", [1, 2]), new("layouts/home.liquid", [3])]);

        Assert.That(ThemePackage.Create(manifest, b, "1.0.0"), Is.EqualTo(ThemePackage.Create(manifest, a, "1.0.0")));
    }

    // Usage

    [TestCase(new[] { "package" }, "needs a theme folder", TestName = "Package_usage_error(no folder)")]
    [TestCase(new[] { "package", "does-not-exist" }, "theme folder not found", TestName = "Package_usage_error(missing folder)")]
    [TestCase(new[] { "package", "x", "--layout", "home" }, "unknown option '--layout'", TestName = "Package_usage_error(unknown option)")]
    public async Task Package_usage_error(string[] args, string message)
    {
        var run = await CliRunner.RunAsync(args);

        Assert.That((run.ExitCode, run.Stdout), Is.EqualTo((Usage, "")));
        Assert.That(run.StderrLines[0], Does.StartWith("opervia-theme: ").And.Contain(message));
    }

    [Test]
    public async Task Package_out_that_is_a_file_is_a_usage_error()
    {
        using var theme = CopyOfFixture();
        var file = Path.Combine(theme.Root, "theme.json");

        var run = await CliRunner.RunAsync("package", theme.Root, "--out", file);

        Assert.That(run.ExitCode, Is.EqualTo(Usage));
        Assert.That(run.StderrLines[0], Does.Contain("is a file, not a folder"));
    }

    /// <summary>A directory link: a symbolic link where the OS allows it, otherwise (Windows without the privilege) a junction.</summary>
    private static void CreateDirectoryLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!OperatingSystem.IsWindows())
            {
                Assert.Ignore($"Can't create a symbolic link here: {ex.Message}");
            }
        }

        using var mklink = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target]) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
        mklink.WaitForExit();
        if (mklink.ExitCode != 0 || !Directory.Exists(link))
        {
            Assert.Ignore("Can't create a symbolic link or a junction here.");
        }
    }
}
