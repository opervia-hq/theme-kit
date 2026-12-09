using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;
using Opervia.ThemeKit.Tests.Mcp;

namespace Opervia.ThemeKit.Tests;

/// <summary>Reading a <c>.optheme</c> package (decision 0005): <see cref="ThemePackage.Read"/>, and every front door that takes one.</summary>
public class PackageReadTests
{
    private const int Ok = 0, Problems = 1, Usage = 2;

    private static string Fixture => Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "basic-theme");

    /// <summary>The fixture's files, as a package holds them.</summary>
    private static List<(string Name, byte[] Data)> FixtureEntries() =>
        ThemeFiles.FromFolder(Fixture).Files is var files ? files.Paths.Select(path => (path, files[path])).ToList() : [];

    /// <summary>The fixture packaged by the writer.</summary>
    private static byte[] FixturePackage() =>
        ThemePackage.Create(ThemeLoader.Load(Fixture).Theme!.Manifest, ThemeFiles.FromFolder(Fixture).Files, "1.0.0");

    /// <summary>A <c>package.json</c> listing <paramref name="listed"/>, which <paramref name="edit"/> may change.</summary>
    private static (string, byte[]) Manifest(IEnumerable<(string Name, byte[] Data)> listed, Action<JsonObject>? edit = null)
    {
        var files = new JsonObject();
        foreach (var (name, data) in listed)
        {
            files[name] = ThemePackage.Hash(data);
        }

        var manifest = new JsonObject
        {
            ["packageVersion"] = 1,
            ["name"] = "basic",
            ["version"] = "0.1.0",
            ["formatVersion"] = 1,
            ["themeKit"] = "1.0.0",
            ["files"] = files,
        };
        edit?.Invoke(manifest);
        return (ThemePackage.ManifestFileName, Encoding.UTF8.GetBytes(manifest.ToJsonString()));
    }

    /// <summary>A zip made by the BCL, not by the package writer: what a hand-made or tampered package looks like.</summary>
    private static byte[] Zip(IEnumerable<(string Name, byte[] Data)> entries, CompressionLevel level = CompressionLevel.NoCompression)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, data) in entries)
            {
                using var stream = zip.CreateEntry(name, level).Open();
                stream.Write(data);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>The fixture's entries plus <paramref name="extra"/>, all listed, plus a valid <c>package.json</c>.</summary>
    private static byte[] ListedZip(params (string Name, byte[] Data)[] extra)
    {
        var entries = FixtureEntries().Concat(extra).ToList();
        return Zip([.. entries, Manifest(entries)]);
    }

    private static ThemePackageReadResult Read(byte[] package) => ThemePackage.Read(new MemoryStream(package), "test.optheme");

    private static (string Path, string Code)[] Found(byte[] package) =>
        Read(package).Problems.Select(p => (p.Path, p.Code)).ToArray();

    private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);

    /// <summary>A folder for package files, removed with the temp theme.</summary>
    private static string WritePackage(TempTheme owner, byte[] package, string name = "basic-0.1.0.optheme")
    {
        var path = Path.Combine(owner.Root, name);
        File.WriteAllBytes(path, package);
        return path;
    }

    // Reading what the writer wrote

    [Test]
    public void A_written_package_reads_back_as_the_same_files()
    {
        var read = Read(FixturePackage());

        Assert.That(read.Problems, Is.Empty);
        Assert.That(read.Files!.Paths, Is.EqualTo(FixtureEntries().Select(e => e.Name)));
        Assert.That(read.Files.Paths.Select(p => read.Files[p]), Is.EqualTo(FixtureEntries().Select(e => e.Data)));
        Assert.That(read.Info, Is.EqualTo(new ThemePackageInfo(1, "basic", "0.1.0", 1, "1.0.0")));
    }

    [Test]
    public void A_deflated_package_with_folder_entries_is_read()
    {
        var entries = FixtureEntries();
        var package = Zip([("assets/", []), ("layouts/", []), .. entries, Manifest(entries)], CompressionLevel.Optimal);

        var read = Read(package);

        Assert.That(read.Problems, Is.Empty);
        Assert.That(read.Files!.Paths, Is.EqualTo(entries.Select(e => e.Name)));
    }

    [Test]
    public void A_package_loads_exactly_as_its_folder()
    {
        var folder = ThemeLoader.Load(Fixture).Theme!;
        var package = ThemeLoader.Load(Read(FixturePackage()).Files!).Theme!;

        Assert.Multiple(() =>
        {
            Assert.That(package.Manifest.Name, Is.EqualTo(folder.Manifest.Name));
            Assert.That(package.Layouts.Values.Select(l => (l.Name, l.Path, l.Body, l.BodyStartLine)), Is.EqualTo(folder.Layouts.Values.Select(l => (l.Name, l.Path, l.Body, l.BodyStartLine))));
            Assert.That(package.Components.Values.Select(c => (c.Name, c.TemplatePath, c.Template, c.SchemaPath)), Is.EqualTo(folder.Components.Values.Select(c => (c.Name, c.TemplatePath, c.Template, c.SchemaPath))));
            Assert.That(package.Snippets, Is.EqualTo(folder.Snippets));
            Assert.That(package.Assets, Is.EqualTo(folder.Assets));
        });
    }

    [Test]
    public void A_byte_order_mark_is_dropped_as_from_a_folder()
    {
        var entries = FixtureEntries().Select(e => e.Name == "snippets/vehicle-card.liquid" ? (e.Name, [0xEF, 0xBB, 0xBF, .. e.Data]) : e).ToList();
        var files = Read(Zip([.. entries, Manifest(entries)])).Files!;

        Assert.That(ThemeLoader.Load(files).Theme!.Snippets["vehicle-card"], Is.EqualTo(ThemeLoader.Load(Fixture).Theme!.Snippets["vehicle-card"]));
    }

    [Test]
    public void ThemeCheck_runs_on_a_package_path()
    {
        using var temp = new TempTheme();
        var path = WritePackage(temp, FixturePackage());

        var check = ThemeCheck.Run(path, TestEngine.Instance);

        Assert.That(check.Problems, Is.Empty);
        Assert.That(check.Renderer, Is.Not.Null);
        Assert.That(check.Files!.Contains("assets/theme.css"), Is.True);
    }

    [Test]
    public void ThemeCheck_of_a_refused_package_reports_only_the_package_problems()
    {
        using var temp = new TempTheme();
        var path = WritePackage(temp, Tamper());

        var check = ThemeCheck.Run(path, TestEngine.Instance);

        Assert.That(check.Theme, Is.Null);
        Assert.That(check.Problems.Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.PackageHashMismatch }));
    }

    /// <summary>The fixture with <c>theme.json</c>'s content changed after <c>package.json</c> was made.</summary>
    private static byte[] Tamper()
    {
        var entries = FixtureEntries();
        var manifest = Manifest(entries);
        var tampered = entries.Select(e => e.Name == "theme.json" ? (e.Name, Text(Encoding.UTF8.GetString(e.Data).Replace("basic", "basik"))) : e);
        return Zip([.. tampered, manifest]);
    }

    // The six problem codes

    [Test]
    public void An_entry_changed_after_packaging_is_a_hash_mismatch()
    {
        Assert.That(Found(Tamper()), Is.EqualTo(new[] { ("theme.json", ProblemCodes.PackageHashMismatch) }));
    }

    [Test]
    public void An_entry_package_json_does_not_list_is_unlisted()
    {
        var entries = FixtureEntries();
        var package = Zip([.. entries, ("assets/extra.css", Text("a{}")), Manifest(entries)]);

        Assert.That(Found(package), Is.EqualTo(new[] { ("assets/extra.css", ProblemCodes.PackageUnlistedEntry) }));
    }

    [Test]
    public void A_listed_file_with_no_entry_is_missing()
    {
        var entries = FixtureEntries();
        var package = Zip([.. entries, Manifest([.. entries, ("snippets/gone.liquid", Text("x"))])]);

        Assert.That(Found(package), Is.EqualTo(new[] { ("snippets/gone.liquid", ProblemCodes.PackageMissingEntry) }));
    }

    [TestCase("../evil.liquid", TestName = "Unsafe_entry_paths_are_refused(dot dot)")]
    [TestCase("layouts/../../evil.liquid", TestName = "Unsafe_entry_paths_are_refused(dot dot inside)")]
    [TestCase("/etc/evil.liquid", TestName = "Unsafe_entry_paths_are_refused(absolute)")]
    [TestCase("C:/evil.liquid", TestName = "Unsafe_entry_paths_are_refused(drive)")]
    [TestCase("assets\\evil.css", TestName = "Unsafe_entry_paths_are_refused(backslash)")]
    [TestCase("assets/./evil.css", TestName = "Unsafe_entry_paths_are_refused(dot)")]
    [TestCase("assets//evil.css", TestName = "Unsafe_entry_paths_are_refused(empty segment)")]
    public void Unsafe_entry_paths_are_refused(string name)
    {
        var problems = Read(ListedZip((name, Text("x")))).Problems;

        Assert.That(problems, Is.Not.Empty);
        Assert.That(problems.Select(p => (p.Path, p.Code)), Has.All.EqualTo((name, ProblemCodes.PackageUnsafePath)));
    }

    [Test]
    public void A_duplicate_entry_is_refused()
    {
        var entries = FixtureEntries();
        var theme = entries.Single(e => e.Name == "theme.json");
        var package = Zip([.. entries, (theme.Name, Text("{}")), Manifest(entries)]);

        Assert.That(Found(package), Is.EqualTo(new[] { ("theme.json", ProblemCodes.PackageUnsafePath) }));
    }

    [Test]
    public void A_duplicate_package_json_is_refused()
    {
        var entries = FixtureEntries();
        var package = Zip([.. entries, Manifest(entries), Manifest(entries)]);

        Assert.That(Found(package), Is.EqualTo(new[] { ("package.json", ProblemCodes.PackageUnsafePath) }));
    }

    [Test]
    public void More_than_10000_entries_is_too_large()
    {
        var many = Enumerable.Range(0, ThemePackage.MaxEntries).Select(n => ($"assets/{n:D5}.txt", Array.Empty<byte>())).ToList();
        var package = Zip([.. many, Manifest(many)]); // 10,001 entries with package.json

        Assert.That(Found(package), Is.EqualTo(new[] { ("package.json", ProblemCodes.PackageTooLarge) }));
    }

    [Test]
    public void Exactly_10000_entries_is_read()
    {
        var many = Enumerable.Range(0, ThemePackage.MaxEntries - 1).Select(n => ($"assets/{n:D5}.txt", Array.Empty<byte>())).ToList();

        Assert.That(Read(Zip([.. many, Manifest(many)])).Problems, Is.Empty);
    }

    [Test]
    public void More_than_50_MB_uncompressed_is_too_large_and_never_expanded()
    {
        // A zip bomb: 50 MB of zeros deflate to about 50 KB.
        var bomb = ("assets/bomb.bin", new byte[ThemePackage.MaxBytes + 1]);
        var package = Zip([bomb, Manifest([bomb])], CompressionLevel.SmallestSize);
        Assert.That(package.Length, Is.LessThan(1_000_000));

        Assert.That(Found(package), Is.EqualTo(new[] { ("assets/bomb.bin", ProblemCodes.PackageTooLarge) }));
    }

    [Test]
    public void Entries_adding_up_to_more_than_50_MB_are_too_large()
    {
        var half = (int)(ThemePackage.MaxBytes / 2);
        var one = ("assets/one.bin", new byte[half]);
        var two = ("assets/two.bin", new byte[half + 1]);

        Assert.That(Found(Zip([one, two, Manifest([one, two])], CompressionLevel.SmallestSize)), Is.EqualTo(new[] { ("assets/two.bin", ProblemCodes.PackageTooLarge) }));
    }

    [Test]
    public void An_entry_larger_than_it_declares_is_refused_without_reading_past_its_size()
    {
        // Stored entries: set the declared uncompressed size (local and central) below the real one.
        var entries = FixtureEntries();
        var package = Zip([.. entries, Manifest(entries)], CompressionLevel.Optimal);
        var lied = LieAboutSize(package, "theme.json");

        // Never read past the declared size: either the extra data is seen (too_large) or the runtime stops at the size and
        // the checksum fails (hash_mismatch, which is what .NET does today). Either way the package is refused.
        Assert.That(Found(lied), Is.EqualTo(new[] { ("theme.json", ProblemCodes.PackageTooLarge) }).Or.EqualTo(new[] { ("theme.json", ProblemCodes.PackageHashMismatch) }));
    }

    /// <summary>Halves an entry's uncompressed size in its local and central headers.</summary>
    private static byte[] LieAboutSize(byte[] zip, string entry)
    {
        var bytes = (byte[])zip.Clone();
        var name = Encoding.UTF8.GetBytes(entry);
        for (var i = 0; i + 46 < bytes.Length; i++)
        {
            var signature = BitConverter.ToUInt32(bytes, i);
            var (nameAt, sizeAt) = signature switch
            {
                0x04034b50u => (i + 30, i + 22),
                0x02014b50u => (i + 46, i + 24),
                _ => (-1, -1),
            };
            if (nameAt >= 0 && bytes.AsSpan(nameAt).StartsWith(name) && BitConverter.ToUInt16(bytes, signature == 0x04034b50u ? i + 26 : i + 28) == name.Length)
            {
                var size = BitConverter.ToUInt32(bytes, sizeAt);
                BitConverter.TryWriteBytes(bytes.AsSpan(sizeAt), size / 2);
            }
        }

        return bytes;
    }

    [Test]
    public void A_package_without_package_json_is_refused()
    {
        Assert.That(Found(Zip(FixtureEntries())), Is.EqualTo(new[] { ("package.json", ProblemCodes.PackageInvalidManifest) }));
    }

    [Test]
    public void A_file_that_is_not_a_zip_is_refused()
    {
        Assert.That(Found(Text("not a zip at all")), Is.EqualTo(new[] { ("test.optheme", ProblemCodes.PackageInvalidManifest) }));
    }

    [TestCase("not json", TestName = "Invalid_package_json_is_refused(not JSON)")]
    [TestCase("[]", TestName = "Invalid_package_json_is_refused(not an object)")]
    [TestCase("""{"packageVersion":2,"name":"basic","version":"0.1.0","formatVersion":1,"themeKit":"1.0.0","files":{}}""", TestName = "Invalid_package_json_is_refused(packageVersion 2)")]
    [TestCase("""{"packageVersion":1,"version":"0.1.0","formatVersion":1,"themeKit":"1.0.0","files":{}}""", TestName = "Invalid_package_json_is_refused(no name)")]
    [TestCase("""{"packageVersion":1,"name":"basic","version":"0.1.0","formatVersion":"1","themeKit":"1.0.0","files":{}}""", TestName = "Invalid_package_json_is_refused(formatVersion a string)")]
    [TestCase("""{"packageVersion":1,"name":"basic","version":"0.1.0","formatVersion":1,"themeKit":"1.0.0"}""", TestName = "Invalid_package_json_is_refused(no files)")]
    [TestCase("""{"packageVersion":1,"name":"basic","version":"0.1.0","formatVersion":1,"themeKit":"1.0.0","files":{"theme.json":"md5-abc"}}""", TestName = "Invalid_package_json_is_refused(not a sha256 hash)")]
    [TestCase("""{"packageVersion":1,"name":"basic","version":"0.1.0","formatVersion":1,"themeKit":"1.0.0","files":{"theme.json":"sha256-AAAA"}}""", TestName = "Invalid_package_json_is_refused(short hash)")]
    [TestCase("""{"packageVersion":1,"name":"basic","version":"0.1.0","formatVersion":1,"themeKit":"1.0.0","files":{"a":"sha256-47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU=","a":"sha256-47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU="}}""", TestName = "Invalid_package_json_is_refused(a path twice)")]
    public void Invalid_package_json_is_refused(string json)
    {
        var problems = Read(Zip([.. FixtureEntries(), ("package.json", Text(json))])).Problems;

        Assert.That(problems, Is.Not.Empty);
        Assert.That(problems.Select(p => (p.Path, p.Code)), Has.All.EqualTo(("package.json", ProblemCodes.PackageInvalidManifest)));
    }

    [Test]
    public void Unknown_package_json_properties_are_ignored()
    {
        var entries = FixtureEntries();
        var package = Zip([.. entries, Manifest(entries, m => m["builtBy"] = "a later tool")]);

        Assert.That(Read(package).Problems, Is.Empty);
    }

    [Test]
    public void A_package_json_listing_an_unsafe_path_is_refused()
    {
        var entries = FixtureEntries();
        var package = Zip([.. entries, Manifest([.. entries, ("../outside.txt", Text("x"))])]);

        Assert.That(Found(package), Is.EqualTo(new[] { ("../outside.txt", ProblemCodes.PackageUnsafePath) }));
    }

    // Limits on the writing side

    [Test]
    public void CheckLimits_refuses_more_files_than_a_package_holds()
    {
        var files = new ThemeFiles(Enumerable.Range(0, ThemePackage.MaxEntries).Select(n => new KeyValuePair<string, byte[]>($"assets/{n:D5}.txt", [])));

        Assert.That(ThemePackage.CheckLimits(files).Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("assets/09999.txt", ProblemCodes.PackageTooLarge) }));
    }

    [Test]
    public void CheckLimits_refuses_more_bytes_than_a_package_holds()
    {
        var files = new ThemeFiles([new("assets/big.bin", new byte[ThemePackage.MaxBytes + 1])]);

        Assert.That(ThemePackage.CheckLimits(files).Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("assets/big.bin", ProblemCodes.PackageTooLarge) }));
    }

    [Test]
    public void CheckLimits_accepts_the_fixture()
    {
        Assert.That(ThemePackage.CheckLimits(ThemeFiles.FromFolder(Fixture).Files), Is.Empty);
    }

    // The CLI

    [Test]
    public async Task Validate_takes_a_package()
    {
        using var temp = new TempTheme();
        var run = await CliRunner.RunAsync("validate", WritePackage(temp, FixturePackage()));

        Assert.That(run.ExitCode, Is.EqualTo(Ok), run.Stdout + run.Stderr);
        Assert.That(run.Stderr, Does.Contain("no problems"));
    }

    [Test]
    public async Task Validate_reports_a_refused_package()
    {
        using var temp = new TempTheme();
        var run = await CliRunner.RunAsync("validate", WritePackage(temp, Tamper()));

        Assert.That(run.ExitCode, Is.EqualTo(Problems));
        Assert.That(run.StdoutLines, Has.Length.EqualTo(1));
        Assert.That(run.StdoutLines[0], Does.StartWith("theme.json: package.hash_mismatch: "));
    }

    [Test]
    public async Task Validate_of_the_written_package_matches_the_folder()
    {
        using var theme = new TempTheme();
        foreach (var (name, data) in FixtureEntries())
        {
            theme.With(name, Encoding.UTF8.GetString(data));
        }

        theme.With("snippets/warn.liquid", "<a href=\"{{ link }}\">x</a>"); // a warning, so both report one problem
        var folderRun = await CliRunner.RunAsync("validate", theme.Root);
        var out_ = Path.Combine(theme.Root, "out");
        var packaged = await CliRunner.RunAsync("package", theme.Root, "--out", out_);
        var packageRun = await CliRunner.RunAsync("validate", packaged.StdoutLines[0]);

        Assert.That(packaged.ExitCode, Is.EqualTo(Ok), packaged.Stderr);
        Assert.That((packageRun.ExitCode, packageRun.Stdout), Is.EqualTo((folderRun.ExitCode, folderRun.Stdout)));
    }

    [Test]
    public async Task Render_of_a_package_matches_the_folder()
    {
        using var temp = new TempTheme();
        var package = WritePackage(temp, FixturePackage());
        var (site, data) = SiteAndData(temp);

        var fromFolder = await CliRunner.RunAsync("render", Fixture, "--layout", "home", "--site", site, "--data", data);
        var fromPackage = await CliRunner.RunAsync("render", package, "--layout", "home", "--site", site, "--data", data);

        Assert.That(fromFolder.ExitCode, Is.EqualTo(Ok), fromFolder.Stderr);
        Assert.That((fromPackage.ExitCode, fromPackage.Stdout), Is.EqualTo((Ok, fromFolder.Stdout)));
    }

    [Test]
    public async Task A_missing_package_is_a_usage_error()
    {
        var run = await CliRunner.RunAsync("validate", "does-not-exist.optheme");

        Assert.That(run.ExitCode, Is.EqualTo(Usage));
        Assert.That(run.Stderr, Does.Contain("theme package not found"));
    }

    [Test]
    public async Task A_file_that_is_not_a_package_is_a_usage_error()
    {
        var run = await CliRunner.RunAsync("validate", Path.Combine(Fixture, "theme.json"));

        Assert.That(run.ExitCode, Is.EqualTo(Usage));
        Assert.That(run.Stderr, Does.Contain("is a file"));
    }

    [Test]
    public async Task Package_does_not_take_a_package()
    {
        using var temp = new TempTheme();
        var run = await CliRunner.RunAsync("package", WritePackage(temp, FixturePackage()), "--out", Path.Combine(temp.Root, "out"));

        Assert.That(run.ExitCode, Is.EqualTo(Usage));
        Assert.That(run.Stderr, Does.Contain("package takes a theme folder"));
        Assert.That(Directory.Exists(Path.Combine(temp.Root, "out")), Is.False);
    }

    [Test]
    public async Task Dev_serves_a_package_and_its_assets()
    {
        using var temp = new TempTheme();
        var package = WritePackage(temp, FixturePackage());
        File.WriteAllText(Path.Combine(temp.Root, "site.json"), "not json: a package's folder is not its theme folder");
        var (site, data) = SiteAndData(temp);

        await using var server = await DevServerProcess.StartAsync(package, "--site", site, "--data", data);
        var home = await server.GetAsync("/");
        var css = await server.GetAsync("/assets/theme.css");
        var outside = await server.RawGetAsync("/assets/../theme.json");
        var missing = await server.GetAsync("/assets/missing.css");

        Assert.Multiple(() =>
        {
            Assert.That((int)home.Status, Is.EqualTo(200), home.Body);
            Assert.That(css.Body, Is.EqualTo(File.ReadAllText(Path.Combine(Fixture, "assets", "theme.css"))));
            Assert.That(css.Response.Content.Headers.ContentType!.MediaType, Is.EqualTo("text/css"));
            Assert.That(outside.Status, Is.EqualTo(404));
            Assert.That((int)missing.Status, Is.EqualTo(404));
        });
    }

    [Test]
    public async Task Dev_shows_a_refused_package_as_a_problem_page()
    {
        using var temp = new TempTheme();
        await using var server = await DevServerProcess.StartAsync(WritePackage(temp, Tamper()));

        var home = await server.GetAsync("/");

        Assert.That((int)home.Status, Is.EqualTo(500));
        Assert.That(home.Body, Does.Contain("package.hash_mismatch"));
    }

    /// <summary>Site values and data the fixture renders with, next to the package.</summary>
    private static (string Site, string Data) SiteAndData(TempTheme temp)
    {
        var site = Path.Combine(temp.Root, "example-site.json");
        var data = Path.Combine(temp.Root, "example-data.json");
        File.WriteAllText(site, """{ "brand": { "logo": { "url": "/assets/logo.png", "alt": "Example Motors", "width": 160, "height": 40 } } }""");
        File.WriteAllText(data, """{ "inventory": [ { "slug": "a", "year": 2024, "make": "Example", "model": "SUV", "price": 32990 } ] }""");
        return (site, data);
    }

    // The MCP server

    [Test]
    public async Task Mcp_validates_and_renders_a_package()
    {
        using var temp = new TempTheme();
        await using var server = await McpServerProcess.StartAsync(WritePackage(temp, FixturePackage()));
        SiteAndData(temp);

        var validate = await server.CallToolAsync("validate_theme");
        var render = await server.CallToolAsync("render_layout", new JsonObject { ["layout"] = "home", ["site"] = "example-site.json", ["data"] = "example-data.json" });

        Assert.That(validate["structuredContent"]!["valid"]!.GetValue<bool>(), Is.True, validate.ToJsonString());
        Assert.That(render["structuredContent"]!["html"]!.GetValue<string>(), Does.Contain("<style>"));
    }

    [Test]
    public async Task Mcp_reports_a_refused_package()
    {
        using var temp = new TempTheme();
        await using var server = await McpServerProcess.StartAsync(WritePackage(temp, Tamper()));

        var validate = (await server.CallToolAsync("validate_theme"))["structuredContent"]!;

        Assert.That(validate["valid"]!.GetValue<bool>(), Is.False);
        Assert.That(validate["problems"]![0]!["code"]!.GetValue<string>(), Is.EqualTo(ProblemCodes.PackageHashMismatch));
    }

    [Test]
    public async Task Mcp_will_not_scaffold_into_a_package()
    {
        using var temp = new TempTheme();
        var package = WritePackage(temp, FixturePackage());
        var before = File.ReadAllBytes(package);
        await using var server = await McpServerProcess.StartAsync(package);

        var result = await server.CallToolAsync("scaffold_component", new JsonObject { ["name"] = "promo" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(File.ReadAllBytes(package), Is.EqualTo(before));
        Assert.That(Directory.Exists(Path.Combine(temp.Root, "components")), Is.False);
    }

    [Test]
    public async Task Mcp_will_not_scaffold_a_schema_for_a_package()
    {
        using var temp = new TempTheme();
        var package = WritePackage(temp, FixturePackage());
        File.WriteAllText(Path.Combine(temp.Root, "sample.json"), """{ "people": [ { "name": "Ada" } ] }""");
        var before = File.ReadAllBytes(package);
        await using var server = await McpServerProcess.StartAsync(package);

        var result = await server.CallToolAsync("scaffold_schema", new JsonObject { ["list"] = "people", ["sample"] = "sample.json" });

        Assert.That(result["isError"]!.GetValue<bool>(), Is.True);
        Assert.That(result["content"]![0]!["text"]!.GetValue<string>(), Does.Contain("read-only"));
        Assert.That(File.ReadAllBytes(package), Is.EqualTo(before));
        Assert.That(Directory.Exists(Path.Combine(temp.Root, "data")), Is.False);
    }

    [Test]
    public async Task Mcp_explains_the_package_codes()
    {
        using var temp = new TempTheme();
        await using var server = await McpServerProcess.StartAsync(WritePackage(temp, FixturePackage()));

        foreach (var code in new[] { ProblemCodes.PackageInvalidManifest, ProblemCodes.PackageHashMismatch, ProblemCodes.PackageUnlistedEntry, ProblemCodes.PackageMissingEntry, ProblemCodes.PackageUnsafePath, ProblemCodes.PackageTooLarge })
        {
            var result = (await server.CallToolAsync("explain_problem", new JsonObject { ["code"] = code }))["structuredContent"]!;

            Assert.That((result["category"]!.GetValue<string>(), result["severity"]!.GetValue<string>()), Is.EqualTo(("Package", "error")), code);
        }
    }

    [Test]
    public async Task Mcp_refuses_a_missing_package()
    {
        var (exitCode, _, stderr) = await McpServerProcess.RunAsync("does-not-exist.optheme");

        Assert.That(exitCode, Is.EqualTo(Usage));
        Assert.That(stderr, Does.Contain("theme package not found"));
    }
}
