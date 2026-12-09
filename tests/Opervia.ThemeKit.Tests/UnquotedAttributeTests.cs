using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary><c>template.unquoted_attribute</c>: an output in an unquoted attribute value lets a space in the data start a new attribute.</summary>
public class UnquotedAttributeTests
{
    [Test]
    public void An_output_in_an_unquoted_class_is_an_error_with_template_and_line()
    {
        using var harness = new RenderHarness().WithLayout("<div>\n<p class={{ record.t }}>x</p>\n</div>");

        var compiled = ThemeRenderer.Compile(harness.Load(), TestEngine.Instance);

        Assert.That(compiled.Renderer, Is.Null);
        var problem = compiled.Problems.Single();
        Assert.That((problem.Path, problem.Code, problem.Severity), Is.EqualTo(("layouts/t.liquid:2", ProblemCodes.TemplateUnquotedAttribute, ProblemSeverity.Error)));
        Assert.That(problem.Message, Does.Contain("unquoted value of the class attribute"));
        Assert.That(problem.Message, Does.EndWith("Quote the value: class=\"{{ record.t }}\"."));
    }

    [TestCase("<p class={{ record.t }}>", "class", TestName = "Any_attribute(class)")]
    [TestCase("<p data-x={{ record.t }}>", "data-x", TestName = "Any_attribute(data-x)")]
    [TestCase("<a href={{ record.t | safe_url }}>", "href", TestName = "Any_attribute(href with safe_url)")]
    [TestCase("<img alt={{ record.t }} src=\"/a.png\">", "alt", TestName = "Any_attribute(before another attribute)")]
    [TestCase("<p CLASS = {{ record.t }}>", "class", TestName = "Any_attribute(upper case, spaces around =)")]
    [TestCase("<p class=a{{ record.t }}>", "class", TestName = "Any_attribute(after part of the value)")]
    [TestCase("<p class={{ record.t | upcase | append: 'x' }}>", "class", TestName = "Any_attribute(with filters)")]
    [TestCase("<p title=\"q\" class={{ record.t }}>", "class", TestName = "Any_attribute(after a quoted attribute)")]
    [TestCase("<p\n  class={{ record.t }}>", "class", TestName = "Any_attribute(on a new line)")]
    public void Any_attribute(string body, string attribute)
    {
        using var harness = new RenderHarness().WithLayout(body);

        var problem = harness.CompileProblems().Single();

        Assert.That(problem.Code, Is.EqualTo(ProblemCodes.TemplateUnquotedAttribute));
        Assert.That(problem.Message, Does.Contain($"the {attribute} attribute"));
    }

    [TestCase("<p class=\"{{ record.t }}\">", TestName = "Quoted_values_pass(double quotes)")]
    [TestCase("<p class='{{ record.t }}'>", TestName = "Quoted_values_pass(single quotes)")]
    [TestCase("<p class=\"a {{ record.t }} b\">", TestName = "Quoted_values_pass(inside a longer value)")]
    [TestCase("<p title=\"x y={{ record.t }}\">", TestName = "Quoted_values_pass(an = inside a quoted value)")]
    [TestCase("<p title='a \"b\" c={{ record.t }}'>", TestName = "Quoted_values_pass(the other quote inside)")]
    [TestCase("<p class=x>{{ record.t }}</p>", TestName = "Quoted_values_pass(text after an unquoted literal)")]
    [TestCase("<p>a=b {{ record.t }}</p>", TestName = "Quoted_values_pass(text with =)")]
    [TestCase("<a href=\"{{ record.t | safe_url }}\">", TestName = "Quoted_values_pass(a safe url)")]
    public void Quoted_values_pass(string body)
    {
        using var harness = new RenderHarness().WithLayout(body);
        Assert.That(harness.CompileProblems(), Is.Empty);
    }

    [Test]
    public void It_is_found_in_sections_and_snippets()
    {
        using var harness = new RenderHarness()
            .With("snippets/card.liquid", "<p data-x={{ record.t }}></p>")
            .With("components/hero/hero.liquid", "<h1 class={{ variant }}>{{ fields.headline }}</h1>");

        var problems = harness.CompileProblems().Where(p => p.Code == ProblemCodes.TemplateUnquotedAttribute);

        Assert.That(problems.Select(p => (p.Path, p.Code)), Is.EquivalentTo(new[]
        {
            ("snippets/card.liquid:1", ProblemCodes.TemplateUnquotedAttribute),
            ("components/hero/hero.liquid:1", ProblemCodes.TemplateUnquotedAttribute),
        }));
    }

    [Test]
    public async Task Validate_reports_it_and_exits_1()
    {
        using var harness = new RenderHarness().WithLayout("<p class={{ record.t }}></p>");

        var run = await CliRunner.RunAsync("validate", harness.Theme.Root);

        Assert.That(run.ExitCode, Is.EqualTo(1));
        Assert.That(run.StdoutLines, Has.Some.StartsWith("layouts/t.liquid:1: template.unquoted_attribute: {{ record.t }} is written into the unquoted value of the class attribute"));
    }
}
