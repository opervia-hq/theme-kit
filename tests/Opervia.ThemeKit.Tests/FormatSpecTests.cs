using System.Reflection;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

/// <summary><see cref="FormatSpec"/>: the embedded specification and per-code explanations.</summary>
public class FormatSpecTests
{
    private static readonly string RepoRoot = typeof(FormatSpecTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(a => a.Key == "RepoRoot").Value!;

    private static IEnumerable<string> AllCodes() =>
        typeof(ProblemCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);

    [Test]
    public void The_embedded_spec_is_the_repository_file()
    {
        var file = File.ReadAllText(Path.Combine(RepoRoot, "spec", "theme-format.md")).Replace("\r\n", "\n");
        Assert.That(FormatSpec.Text, Is.EqualTo(file));
    }

    [TestCaseSource(nameof(AllCodes))]
    public void Every_code_has_an_explanation(string code)
    {
        var explanation = FormatSpec.Explain(code);

        Assert.That(explanation, Is.Not.Null);
        Assert.That(explanation!.Code, Is.EqualTo(code));
        Assert.That(explanation.Category, Is.Not.Empty.And.Not.StartWith("#"));
        Assert.That(explanation.RaisedWhen, Is.Not.Empty.And.Not.Contain(" | "));
        Assert.That(explanation.Path, Is.Not.Empty.And.Not.Contain("|"));
    }

    [Test]
    public void Exactly_the_warning_codes_are_explained_as_warnings()
    {
        var warnings = AllCodes().Where(code => FormatSpec.Explain(code)!.Severity == ProblemSeverity.Warning);

        Assert.That(warnings, Is.EquivalentTo(new[]
        {
            ProblemCodes.TemplateUnsafeUrl, ProblemCodes.TemplateDataInStyle, ProblemCodes.SiteListTooLong,
            ProblemCodes.SiteUnknownField, ProblemCodes.DefaultsUnknownField,
        }));
        Assert.That(FormatSpec.Explain(ProblemCodes.TemplateUnsafeUrl)!.RaisedWhen, Does.StartWith("An output starts"), "the **Warning.** marker is removed");
    }

    [Test]
    public void Explanations_carry_the_spec_text()
    {
        var explanation = FormatSpec.Explain(ProblemCodes.ThemeMissingLayouts)!;

        Assert.That(explanation.Category, Is.EqualTo("Theme"));
        Assert.That(explanation.Severity, Is.EqualTo(ProblemSeverity.Error));
        Assert.That(explanation.RaisedWhen, Does.StartWith("`layouts/` has no `.liquid` files."));
        Assert.That(explanation.Path, Is.EqualTo("`layouts`"));
    }

    [TestCase("nope.nope")]
    [TestCase("theme")]
    [TestCase("")]
    [TestCase("money")]
    public void Unknown_codes_have_no_explanation(string code)
    {
        Assert.That(FormatSpec.Explain(code), Is.Null);
    }

    [Test]
    public void Codes_lists_every_code_once()
    {
        Assert.That(FormatSpec.Codes(), Is.EquivalentTo(AllCodes()));
    }
}
