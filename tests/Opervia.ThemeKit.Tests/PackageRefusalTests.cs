using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// <c>package.missing_data_schema</c> and <c>package.undeclared_field</c> (decision 0006, amending 0005): the warnings
/// <c>validate</c> gives become errors when packaging, so a package always says what data it reads.
/// </summary>
public class PackageRefusalTests
{
    private const string ListLayout = "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n";

    [Test]
    public void Refusals_turn_the_two_warnings_into_package_errors()
    {
        var problems = ThemePackage.Refusals(
        [
            new Problem("layouts/a.liquid", ProblemCodes.DataMissingSchema, "no schema", ProblemSeverity.Warning),
            new Problem("snippets/card.liquid:3", ProblemCodes.TemplateUndeclaredField, "undeclared", ProblemSeverity.Warning),
            new Problem("snippets/card.liquid:4", ProblemCodes.TemplateUnsafeUrl, "unsafe", ProblemSeverity.Warning),
            new Problem("theme.json", ProblemCodes.ThemeMissingProperty, "missing"),
        ]);

        Assert.That(problems, Is.EqualTo(new[]
        {
            new Problem("layouts/a.liquid", ProblemCodes.PackageMissingDataSchema, "no schema"),
            new Problem("snippets/card.liquid:3", ProblemCodes.PackageUndeclaredField, "undeclared"),
            new Problem("snippets/card.liquid:4", ProblemCodes.TemplateUnsafeUrl, "unsafe", ProblemSeverity.Warning),
            new Problem("theme.json", ProblemCodes.ThemeMissingProperty, "missing"),
        }));
    }

    [Test]
    public async Task Package_refuses_a_list_without_a_schema_that_validate_only_warns_about()
    {
        using var harness = new RenderHarness().WithLayout("---\n{ \"data\": { \"source\": \"other\", \"mode\": \"list\" } }\n---\n<p></p>");
        var folder = Path.Combine(harness.Theme.Root, "out");

        var validate = await CliRunner.RunAsync("validate", harness.Theme.Root);
        var package = await CliRunner.RunAsync("package", harness.Theme.Root, "--out", folder);

        Assert.That(validate.ExitCode, Is.EqualTo(0));
        Assert.That(validate.Stdout, Does.Contain("layouts/t.liquid: data.missing_schema: warning:"));
        Assert.That(package.ExitCode, Is.EqualTo(1));
        Assert.That(package.StderrLines, Has.Some.StartsWith("layouts/t.liquid: package.missing_data_schema: Layout reads the list \"other\""));
        Assert.That(package.Stderr, Does.Not.Contain("data.missing_schema"));
        Assert.That(Directory.Exists(folder), Is.False, "nothing is written");
    }

    [Test]
    public async Task Package_refuses_an_undeclared_field_that_validate_only_warns_about()
    {
        using var harness = new RenderHarness().WithLayout(ListLayout + "{% for r in records %}\n{{ r.colour }}{% endfor %}");
        var folder = Path.Combine(harness.Theme.Root, "out");

        var validate = await CliRunner.RunAsync("validate", harness.Theme.Root);
        var package = await CliRunner.RunAsync("package", harness.Theme.Root, "--out", folder);

        Assert.That(validate.ExitCode, Is.EqualTo(0));
        Assert.That(validate.Stdout, Does.Contain("layouts/t.liquid:5: template.undeclared_field: warning:"));
        Assert.That(package.ExitCode, Is.EqualTo(1));
        Assert.That(package.StderrLines, Has.Some.StartsWith("layouts/t.liquid:5: package.undeclared_field: \"colour\" isn't a field of the \"inventory\" list"));
        Assert.That(package.StderrLines.Last(), Does.EndWith("1 error(s); no package written"));
        Assert.That(Directory.Exists(folder), Is.False, "nothing is written");
    }

    [Test]
    public async Task Other_warnings_still_let_the_package_be_written()
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", "<a href=\"{{ record.link }}\">");
        var folder = Path.Combine(harness.Theme.Root, "out");

        var package = await CliRunner.RunAsync("package", harness.Theme.Root, "--out", folder);

        Assert.That(package.ExitCode, Is.EqualTo(0), package.Stderr);
        Assert.That(package.Stderr, Does.Contain("template.unsafe_url: warning:"));
        Assert.That(Directory.GetFiles(folder), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task The_starter_theme_packages_with_no_problems()
    {
        using var temp = new TempTheme();
        var theme = Path.Combine(temp.Root, "starter");
        Assert.That((await CliRunner.RunAsync("init", theme)).ExitCode, Is.EqualTo(0));

        var package = await CliRunner.RunAsync("package", theme, "--out", Path.Combine(temp.Root, "out"));

        Assert.That((package.ExitCode, package.Stderr), Is.EqualTo((0, "")));
    }
}
