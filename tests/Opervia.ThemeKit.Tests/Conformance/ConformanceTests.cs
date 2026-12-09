using System.Reflection;

namespace Opervia.ThemeKit.Tests.Conformance;

/// <summary>The conformance suite in <c>spec/conformance/</c> (slice 8), and the runner that checks it.</summary>
public class ConformanceTests
{
    private static readonly string SuiteDirectory = Path.Combine(
        typeof(ConformanceTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepoRoot").Value!,
        "spec", "conformance");

    public static IEnumerable<string> Cases() =>
        Directory.EnumerateDirectories(SuiteDirectory).Select(Path.GetFileName).Order(StringComparer.Ordinal)!;

    [TestCaseSource(nameof(Cases))]
    public async Task Case_passes(string name)
    {
        Assert.That(await ConformanceRunner.RunAsync(Path.Combine(SuiteDirectory, name)), Is.Null);
    }

    [Test]
    public void Suite_has_list_record_and_overrides_cases()
    {
        Assert.That(Cases(), Is.SupersetOf(new[] { "list", "record", "overrides" }));
    }

    [Test]
    public async Task The_data_schema_case_renders_the_same_without_its_schema()
    {
        // Schemas are a contract and a check, never a converter: removing one changes the warnings, not the page.
        using var copy = CopyCase("data-schema");
        Directory.Delete(Path.Combine(copy.Path, ConformanceRunner.ThemeFolder, "data"), recursive: true);
        File.WriteAllText(Path.Combine(copy.Path, ConformanceRunner.RequestFile), """{ "layout": "home", "problems": ["layouts/home.liquid: data.missing_schema"] }""");

        Assert.That(await ConformanceRunner.RunAsync(copy.Path), Is.Null);
    }

    [Test]
    public async Task Runner_reports_sample_data_warnings()
    {
        using var copy = CopyCase("data-schema");
        File.WriteAllText(Path.Combine(copy.Path, ConformanceRunner.RequestFile), """{ "layout": "home", "problems": ["snippets/card.liquid:4: template.undeclared_field"] }""");

        Assert.That(await ConformanceRunner.RunAsync(copy.Path), Does.StartWith("problems differ").And.Contain("data.json#listings[1].price: data.invalid_field_type"));
    }

    // Normalisation

    [TestCase("<p>a</p>\n  <p>b</p>", "<p>a</p><p>b</p>")]
    [TestCase("<p>a   \n b</p>", "<p>a b</p>")]
    [TestCase("\n\t <html> \n", "<html>")]
    [TestCase("<b>x</b> y", "<b>x</b> y")]
    [TestCase("<a title=\"a  b\">", "<a title=\"a b\">")]
    public void Normalization_collapses_whitespace_and_drops_it_between_tags(string html, string expected)
    {
        Assert.That(ConformanceRunner.NormalizeHtml(html), Is.EqualTo(expected));
    }

    [Test]
    public void Normalization_keeps_text_next_to_tags()
    {
        Assert.That(ConformanceRunner.NormalizeHtml("<p>a</p>b"), Is.Not.EqualTo(ConformanceRunner.NormalizeHtml("<p>a</p> b")));
    }

    // The runner fails when it should

    [Test]
    public async Task Runner_fails_when_the_html_differs()
    {
        using var copy = CopyCase("list");
        Edit(copy, ConformanceRunner.ExpectedFile, html => html.Replace("$32,990", "$32,991"));

        Assert.That(await ConformanceRunner.RunAsync(copy.Path), Does.StartWith("HTML differs").And.Contain("$32,991"));
    }

    [Test]
    public async Task Runner_fails_when_an_expected_problem_does_not_occur()
    {
        using var copy = CopyCase("list");
        File.WriteAllText(Path.Combine(copy.Path, ConformanceRunner.RequestFile), """{ "layout": "home", "problems": ["site.json: site.invalid_link"] }""");

        Assert.That(await ConformanceRunner.RunAsync(copy.Path), Does.StartWith("problems differ"));
    }

    [Test]
    public async Task Runner_fails_when_a_problem_is_not_expected()
    {
        using var copy = CopyCase("untrusted-data");
        File.WriteAllText(Path.Combine(copy.Path, ConformanceRunner.RequestFile), """{ "layout": "home" }""");

        Assert.That(await ConformanceRunner.RunAsync(copy.Path), Does.StartWith("problems differ").And.Contain("site.invalid_link"));
    }

    [Test]
    public async Task Runner_fails_when_the_theme_has_errors()
    {
        using var copy = CopyCase("list");
        File.WriteAllText(Path.Combine(copy.Path, "theme", "layouts", "home.liquid"), "{% if %}");

        Assert.That(await ConformanceRunner.RunAsync(copy.Path), Does.StartWith("the theme has errors").And.Contain("template.parse_error"));
    }

    [Test]
    public async Task Runner_fails_when_the_record_does_not_exist()
    {
        using var copy = CopyCase("record");
        File.WriteAllText(Path.Combine(copy.Path, ConformanceRunner.RequestFile), """{ "layout": "vehicle", "key": "no-such-car" }""");

        Assert.That(await ConformanceRunner.RunAsync(copy.Path), Does.Contain("no-such-car"));
    }

    [TestCase(ConformanceRunner.ExpectedFile)]
    [TestCase(ConformanceRunner.RequestFile)]
    public async Task Runner_fails_when_a_required_file_is_missing(string file)
    {
        using var copy = CopyCase("list");
        File.Delete(Path.Combine(copy.Path, file));

        Assert.That(await ConformanceRunner.RunAsync(copy.Path), Is.EqualTo($"missing {file}"));
    }

    [TestCase("""{ "layout": "home", "site": "x" }""", "unknown property \"site\"")]
    [TestCase("""{ "key": "x" }""", "\"layout\" must be a string")]
    [TestCase("""{ "layout": "home", "key": 1 }""", "\"key\" must be a string")]
    [TestCase("""{ "layout": "home", "url": true }""", "\"url\" must be a string")]
    [TestCase("""{ "layout": "home", "problems": "x" }""", "\"problems\" must be a list")]
    [TestCase("""[]""", "must be a JSON object")]
    public async Task Runner_rejects_a_malformed_request(string request, string message)
    {
        using var copy = CopyCase("list");
        File.WriteAllText(Path.Combine(copy.Path, ConformanceRunner.RequestFile), request);

        Assert.That(await ConformanceRunner.RunAsync(copy.Path), Does.StartWith(ConformanceRunner.RequestFile).And.Contain(message));
    }

    private static void Edit(TempCase copy, string file, Func<string, string> change)
    {
        var path = Path.Combine(copy.Path, file);
        var before = File.ReadAllText(path);
        var after = change(before);
        Assert.That(after, Is.Not.EqualTo(before), "the edit should change the file");
        File.WriteAllText(path, after);
    }

    private static TempCase CopyCase(string name)
    {
        var target = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "opervia-conformance-" + Guid.NewGuid().ToString("N"));
        var source = System.IO.Path.Combine(SuiteDirectory, name);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = System.IO.Path.Combine(target, System.IO.Path.GetRelativePath(source, file));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }

        return new TempCase(target);
    }

    private sealed class TempCase(string path) : IDisposable
    {
        public string Path { get; } = path;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
