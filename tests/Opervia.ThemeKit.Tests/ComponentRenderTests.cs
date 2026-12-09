using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary><c>template.component_render</c> (open question 12): components are placed only with <c>{% section %}</c>.</summary>
public class ComponentRenderTests
{
    [Test]
    public void Rendering_a_component_as_a_snippet_is_an_error_pointing_to_section()
    {
        using var harness = new RenderHarness().WithLayout("<p></p>\n{% render \"components/hero\" %}");

        var compiled = ThemeRenderer.Compile(harness.Load(), TestEngine.Instance);

        Assert.That(compiled.Renderer, Is.Null);
        var problem = compiled.Problems.Single();
        Assert.That((problem.Path, problem.Code, problem.Severity), Is.EqualTo(("layouts/t.liquid:2", ProblemCodes.TemplateComponentRender, ProblemSeverity.Error)));
        Assert.That(problem.Message, Is.EqualTo("{% render \"components/hero\" %} renders a component as a snippet, which isn't supported: place it with {% section \"hero\" %}, which gives it its variant and fields."));
    }

    [TestCase("{% render 'components/hero', record: x %}", TestName = "Every_form_is_refused(arguments)")]
    [TestCase("{% render 'components/hero' for records as r %}", TestName = "Every_form_is_refused(for)")]
    [TestCase("{% render 'components/nope' %}", TestName = "Every_form_is_refused(a component that doesn't exist)")]
    public void Every_form_is_refused(string body)
    {
        using var harness = new RenderHarness().WithLayout(body);
        Assert.That(harness.CompileProblems().Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.TemplateComponentRender }));
    }

    [Test]
    public void It_is_found_in_components_and_snippets_too()
    {
        using var harness = new RenderHarness()
            .With("snippets/card.liquid", "{% render 'components/hero' %}")
            .With("components/hero/hero.liquid", "<h1>{{ fields.headline }}</h1>{% render 'components/hero' %}");

        Assert.That(harness.CompileProblems().Select(p => (p.Path, p.Code)), Is.EquivalentTo(new[]
        {
            ("snippets/card.liquid:1", ProblemCodes.TemplateComponentRender),
            ("components/hero/hero.liquid:1", ProblemCodes.TemplateComponentRender),
        }));
    }

    [Test]
    public async Task Section_and_snippets_still_render()
    {
        using var harness = new RenderHarness().WithLayout("---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n{% section 'hero' %}{% render 'card', record: records.first %}");
        Assert.That(await harness.RenderHtmlAsync(), Is.EqualTo("<h1 class=\"split\">Theme headline</h1><a>Browse</a><p>Alpha|$32,990</p>"));
    }

    [Test]
    public void The_text_in_a_comment_is_fine()
    {
        using var harness = new RenderHarness().WithLayout("{% comment %}{% render 'components/hero' %}{% endcomment %}");
        Assert.That(harness.CompileProblems(), Is.Empty);
    }

    [Test]
    public async Task Validate_reports_it_and_exits_1()
    {
        using var harness = new RenderHarness().WithLayout("{% render 'components/hero' %}");

        var run = await CliRunner.RunAsync("validate", harness.Theme.Root);

        Assert.That(run.ExitCode, Is.EqualTo(1));
        Assert.That(run.StdoutLines, Has.Some.StartsWith("layouts/t.liquid:1: template.component_render: {% render \"components/hero\" %}"));
    }
}
