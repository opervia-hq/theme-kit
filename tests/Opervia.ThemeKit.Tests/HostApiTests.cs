using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// What a host needs beyond rendering, through the public API alone: checking a package held in memory, its
/// <c>package.json</c> description, its assets, the dev server's routes and checking data against the theme's schemas.
/// </summary>
public class HostApiTests
{
    private static string Fixture => Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "basic-theme");

    private static byte[] FixturePackage() =>
        ThemePackage.Create(ThemeLoader.Load(Fixture).Theme!.Manifest, ThemeFiles.FromFolder(Fixture).Files, "1.0.0");

    // Checking a package from a stream

    [Test]
    public void A_package_in_memory_is_checked_and_described()
    {
        using var stream = new MemoryStream(FixturePackage());

        var check = ThemeCheck.Run(stream, "basic-0.1.0.optheme");

        Assert.That(check.Problems, Is.Empty);
        Assert.That(check.Renderer, Is.Not.Null);
        Assert.That(check.Package, Is.Not.Null);
        Assert.That(
            (check.Package!.PackageVersion, check.Package.Name, check.Package.Version, check.Package.FormatVersion, check.Package.ThemeKit),
            Is.EqualTo((1, "basic", "0.1.0", 1, "1.0.0")));
    }

    [Test]
    public void A_stream_that_cannot_seek_is_read_too()
    {
        using var stream = new ForwardOnlyStream(FixturePackage());

        var check = ThemeCheck.Run(stream, "basic-0.1.0.optheme");

        Assert.That(check.Problems, Is.Empty);
        Assert.That(check.Package!.Name, Is.EqualTo("basic"));
    }

    [Test]
    public void A_stream_that_cannot_seek_and_is_too_large_is_refused_without_reading_it_all()
    {
        // Throws once read past twice the limit: buffering the whole stream would fail the test.
        using var stream = new GeneratedStream(failAfter: 2 * ThemePackage.MaxFileBytes);

        var check = ThemeCheck.Run(stream, "huge.optheme");

        Assert.That(check.Theme, Is.Null);
        Assert.That(check.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("huge.optheme", ProblemCodes.PackageTooLarge) }));
        Assert.That(stream.BytesRead, Is.EqualTo(ThemePackage.MaxFileBytes + 1));
    }

    [Test]
    public void A_stream_that_cannot_seek_is_refused_as_a_seekable_one_of_the_same_size()
    {
        var tooLarge = new byte[ThemePackage.MaxFileBytes + 1];
        var atLimit = tooLarge.AsMemory(0, (int)ThemePackage.MaxFileBytes).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(Codes(new MemoryStream(tooLarge)), Is.EqualTo(new[] { ProblemCodes.PackageTooLarge }));
            Assert.That(Codes(new ForwardOnlyStream(tooLarge)), Is.EqualTo(new[] { ProblemCodes.PackageTooLarge }));

            // At the limit, both are read as a zip; zeros aren't one, so both are refused the same other way.
            Assert.That(Codes(new ForwardOnlyStream(atLimit)), Is.EqualTo(Codes(new MemoryStream(atLimit))).And.Not.Contain(ProblemCodes.PackageTooLarge));
        });

        static string[] Codes(Stream stream) => ThemeCheck.Run(stream, "p.optheme").Problems.Select(p => p.Code).ToArray();
    }

    [Test]
    public void A_tampered_package_from_a_stream_is_refused_with_only_its_package_problems()
    {
        var tampered = Rezip(FixturePackage(), "theme.json", data => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(data).Replace("basic", "basik")));

        var check = ThemeCheck.Run(new MemoryStream(tampered), "basic-0.1.0.optheme");

        Assert.That(check.Theme, Is.Null);
        Assert.That(check.Package, Is.Null);
        Assert.That(check.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("theme.json", ProblemCodes.PackageHashMismatch) }));
        Assert.That(check.FindAsset("theme.css"), Is.Null);
    }

    [Test]
    public void Not_a_zip_is_refused_with_the_package_name_as_path()
    {
        var check = ThemeCheck.Run(new MemoryStream("not a zip"u8.ToArray()), "upload.optheme");

        Assert.That(check.Problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("upload.optheme", ProblemCodes.PackageInvalidManifest) }));
    }

    [Test]
    public void A_folder_has_no_package_description()
    {
        Assert.That(ThemeCheck.Run(Fixture).Package, Is.Null);
    }

    [Test]
    public void The_stream_is_left_open()
    {
        var stream = new MemoryStream(FixturePackage());

        ThemeCheck.Run(stream, "basic-0.1.0.optheme");

        Assert.That(stream.CanRead, Is.True);
    }

    /// <summary>The package with one entry's bytes changed after it was written.</summary>
    private static byte[] Rezip(byte[] package, string entryName, Func<byte[], byte[]> change)
    {
        using var input = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                using var source = new MemoryStream();
                using (var read = entry.Open())
                {
                    read.CopyTo(source);
                }

                var data = entry.FullName == entryName ? change(source.ToArray()) : source.ToArray();
                using var write = zip.CreateEntry(entry.FullName, CompressionLevel.NoCompression).Open();
                write.Write(data);
            }
        }

        return output.ToArray();
    }

    // Assets

    [Test]
    public void An_asset_is_found_in_a_package_with_its_content_type()
    {
        var check = ThemeCheck.Run(new MemoryStream(FixturePackage()), "basic-0.1.0.optheme");

        var asset = check.FindAsset("theme.css");

        Assert.That(asset, Is.Not.Null);
        Assert.That(asset!.Path, Is.EqualTo("assets/theme.css"));
        Assert.That(asset.ContentType, Is.EqualTo("text/css; charset=utf-8"));
        Assert.That(asset.Content.ToArray(), Is.EqualTo(File.ReadAllBytes(Path.Combine(Fixture, "assets", "theme.css"))));
    }

    [Test]
    public void An_asset_is_found_in_a_folder_as_in_a_package()
    {
        var fromFolder = ThemeCheck.Run(Fixture).FindAsset("theme.css")!;
        var fromPackage = ThemeCheck.Run(new MemoryStream(FixturePackage()), "basic-0.1.0.optheme").FindAsset("theme.css")!;

        Assert.That((fromFolder.Path, fromFolder.ContentType), Is.EqualTo((fromPackage.Path, fromPackage.ContentType)));
        Assert.That(fromFolder.Content.ToArray(), Is.EqualTo(fromPackage.Content.ToArray()));
    }

    [TestCase("img/logo.png", "image/png")]
    [TestCase("fonts/a.woff2", "font/woff2")]
    [TestCase("app.JS", "text/javascript; charset=utf-8")]
    [TestCase("data.bin", "application/octet-stream")]
    [TestCase("README", "application/octet-stream")]
    public void Content_types_follow_the_dev_server(string assetPath, string contentType)
    {
        using var theme = new RenderHarness();
        theme.Theme.With($"assets/{assetPath}", "x");

        Assert.That(ThemeCheck.Run(theme.Theme.Root).FindAsset(assetPath)!.ContentType, Is.EqualTo(contentType));
    }

    [TestCase("missing.css")]
    [TestCase("")]
    [TestCase("../theme.json")]
    [TestCase("./theme.css")]
    [TestCase("a//theme.css")]
    [TestCase("..\\theme.json")]
    [TestCase("C:/Windows/win.ini")]
    [TestCase("/theme.css")]
    public void An_unsafe_or_missing_asset_is_not_found(string assetPath)
    {
        Assert.That(ThemeCheck.Run(Fixture).FindAsset(assetPath), Is.Null);
        Assert.That(ThemeCheck.Run(new MemoryStream(FixturePackage()), "basic-0.1.0.optheme").FindAsset(assetPath), Is.Null);
    }

    [Test]
    public void Only_the_assets_folder_is_served()
    {
        // theme.json is in the package, but not under assets/.
        var check = ThemeCheck.Run(new MemoryStream(FixturePackage()), "basic-0.1.0.optheme");

        Assert.That(check.FindAsset("../theme.json"), Is.Null);
        Assert.That(check.FindAsset("theme.json"), Is.Null);
    }

    [Test]
    public void An_asset_is_found_while_the_theme_has_errors()
    {
        using var harness = new RenderHarness();
        harness.Theme.With("assets/theme.css", "a{}").With("layouts/broken.liquid", "{% if %}");

        var check = ThemeCheck.Run(harness.Theme.Root);

        Assert.That(check.IsValid, Is.False);
        Assert.That(check.FindAsset("theme.css"), Is.Not.Null);
    }

    // Routes

    [TestCase("/", ThemeRequestKind.Page, "home", null, null)]
    [TestCase("", ThemeRequestKind.Page, "home", null, null)]
    [TestCase("/listing", ThemeRequestKind.Page, "listing", null, null)]
    [TestCase("/listing/", ThemeRequestKind.Page, "listing", null, null)]
    [TestCase("/vehicle/2024-example-suv", ThemeRequestKind.Page, "vehicle", "2024-example-suv", null)]
    [TestCase("/vehicle/a%20b", ThemeRequestKind.Page, "vehicle", "a b", null)]
    [TestCase("/assets/theme.css", ThemeRequestKind.Asset, null, null, "theme.css")]
    [TestCase("/assets/img/a%20b.png", ThemeRequestKind.Asset, null, null, "img/a b.png")]
    public void Paths_match_the_dev_server_routes(string path, ThemeRequestKind kind, string? layout, string? key, string? assetPath)
    {
        var request = ThemeRoutes.Match(path);

        Assert.That((request.Kind, request.Layout, request.Key, request.AssetPath, request.Message), Is.EqualTo((kind, layout, key, assetPath, (string?)null)));
    }

    [TestCase("/a/b/c", "No page at /a/b/c.")]
    [TestCase("/assets", "No asset at /assets/.")]
    [TestCase("/assets/../theme.json", "No asset at /assets/../theme.json.")]
    [TestCase("/assets/%2e%2e/theme.json", "No asset at /assets/../theme.json.")]
    [TestCase("/assets/a%2Fb.css", "No asset at /assets/a/b.css.")]
    [TestCase("/assets/a%5Cb.css", "No asset at /assets/a\\b.css.")]
    [TestCase("/assets/C:/x.css", "No asset at /assets/C:/x.css.")]
    [TestCase("/assets/a%00.css", "No asset at /assets/a\0.css.")]
    [TestCase("/assets/./theme.css", "No asset at /assets/./theme.css.")]
    public void Other_paths_are_not_found(string path, string message)
    {
        var request = ThemeRoutes.Match(path);

        Assert.That((request.Kind, request.Message), Is.EqualTo((ThemeRequestKind.NotFound, message)));
    }

    [TestCase("/", ThemeRequestKind.Page, null)]
    [TestCase("/vehicle/a", ThemeRequestKind.Page, null)]
    [TestCase("/assets/theme.css", ThemeRequestKind.Asset, null)]
    [TestCase("/listing", ThemeRequestKind.NotFound, "The theme has no layout \"listing\".")]
    [TestCase("/vehicle", ThemeRequestKind.NotFound, "Layout \"vehicle\" shows one record: open /vehicle/<slug>.")]
    [TestCase("/home/a", ThemeRequestKind.NotFound, "Layout \"home\" is not a record layout: open /.")]
    public void Paths_are_matched_against_the_theme(string path, ThemeRequestKind kind, string? message)
    {
        using var harness = new RenderHarness();
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;

        var request = ThemeRoutes.Match(path, theme);

        Assert.That((request.Kind, request.Message), Is.EqualTo((kind, message)));
    }

    // Data

    [Test]
    public void Data_in_the_theme_s_shape_has_no_problems()
    {
        using var harness = new RenderHarness();
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;

        Assert.That(DataChecker.Check(theme, RenderHarness.Inventory()), Is.Empty);
    }

    [Test]
    public void Data_not_in_the_theme_s_shape_is_reported_with_the_given_file_name()
    {
        using var harness = new RenderHarness();
        var theme = ThemeCheck.Run(harness.Theme.Root).Theme!;
        var data = JsonNode.Parse("""{ "inventory": [ { "model": "No slug", "price": "free" } ] }""")!.AsObject();

        var problems = DataChecker.Check(theme, data, "snapshot-1.json");

        Assert.That(problems.Select(p => p.Code), Is.EquivalentTo(new[] { ProblemCodes.DataMissingField, ProblemCodes.DataInvalidFieldType }));
        Assert.That(problems.Select(p => p.Path), Has.All.StartWith("snapshot-1.json"));
    }

    /// <summary>An endless forward-only stream of zeros that throws once more than <c>failAfter</c> bytes are read.</summary>
    private sealed class GeneratedStream(long failAfter) : Stream
    {
        public long BytesRead { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (BytesRead + count > failAfter)
            {
                throw new InvalidOperationException($"Read past {failAfter:N0} bytes: the stream was buffered whole.");
            }

            Array.Clear(buffer, offset, count);
            BytesRead += count;
            return count;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A stream that can only be read forwards, like a network response.</summary>
    private sealed class ForwardOnlyStream(byte[] data) : Stream
    {
        private readonly MemoryStream inner = new(data);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
