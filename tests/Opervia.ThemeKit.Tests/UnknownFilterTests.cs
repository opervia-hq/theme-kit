using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

/// <summary><c>template.unknown_filter</c> (open question 35) and the "did you mean" behind it.</summary>
public class UnknownFilterTests
{
    private static Problem[] Unknown(RenderHarness harness) =>
        harness.CompileProblems().Where(p => p.Code == ProblemCodes.TemplateUnknownFilter).ToArray();

    [Test]
    public void A_misspelled_filter_warns_with_the_line_and_a_suggestion()
    {
        using var harness = new RenderHarness().With("snippets/card.liquid", "<p>{{ record.model }}</p>\n<a href=\"{{ record.link | saf_url }}\">");

        var problem = Unknown(harness).Single();

        Assert.That((problem.Path, problem.Severity), Is.EqualTo(("snippets/card.liquid:2", ProblemSeverity.Warning)));
        Assert.That(problem.Message, Is.EqualTo("\"saf_url\" isn't a filter, so it does nothing: the value is written unchanged. Did you mean \"safe_url\"?"));
    }

    [Test]
    public void The_warning_blocks_nothing_and_the_filter_does_nothing()
    {
        using var harness = new RenderHarness().WithLayout("{{ 'Tom' | shout }}").Allowing(ProblemCodes.TemplateUnknownFilter);
        Assert.That(harness.RenderHtmlAsync().Result, Is.EqualTo("Tom"));
    }

    [TestCase("{{ x | upcsae }}", "upcsae", "upcase", TestName = "Unknown_filters_are_found_everywhere(swapped letters)")]
    [TestCase("{{ x | Upcase }}", "Upcase", "upcase", TestName = "Unknown_filters_are_found_everywhere(case differs)")]
    [TestCase("{{ x | downcase | mony }}", "mony", "money", TestName = "Unknown_filters_are_found_everywhere(after a known filter)")]
    [TestCase("{% assign y = x | markdwn %}{{ y }}", "markdwn", "markdown", TestName = "Unknown_filters_are_found_everywhere(in assign)")]
    [TestCase("{% for r in records %}{% if r %}{{ r.price | numbr }}{% endif %}{% endfor %}", "numbr", "number", TestName = "Unknown_filters_are_found_everywhere(in a loop and if)")]
    [TestCase("{% capture c %}{{ x | asset_ur }}{% endcapture %}{{ c }}", "asset_ur", "asset_url", TestName = "Unknown_filters_are_found_everywhere(in capture)")]
    [TestCase("{{ x | frobnicate }}", "frobnicate", null, TestName = "Unknown_filters_are_found_everywhere(nothing close)")]
    public void Unknown_filters_are_found_everywhere(string body, string name, string? suggestion)
    {
        using var harness = new RenderHarness().WithLayout(body);

        var problem = Unknown(harness).Single();

        Assert.That(problem.Message, Does.StartWith($"\"{name}\" isn't a filter"));
        Assert.That(problem.Message, suggestion is null ? Does.Not.Contain("Did you mean") : Does.EndWith($"Did you mean \"{suggestion}\"?"));
    }

    [TestCase("{{ x | upcase | downcase | strip | append: '!' | size }}", TestName = "Known_filters_are_silent(Liquid)")]
    [TestCase("{{ 3 | money }}{{ 3 | number }}{{ 'a' | asset_url }}{{ 'b' | safe_url }}{{ 'c' | absolute_url }}{{ 'd' | markdown }}{{ 'e' | raw }}", TestName = "Known_filters_are_silent(theme filters)")]
    [TestCase("{% comment %}{{ x | nope }}{% endcomment %}{% raw %}{{ x | nope }}{% endraw %}", TestName = "Known_filters_are_silent(comment and raw)")]
    public void Known_filters_are_silent(string body)
    {
        using var harness = new RenderHarness().WithLayout(body);
        Assert.That(Unknown(harness), Is.Empty);
    }

    [Test]
    public void Each_use_is_reported()
    {
        using var harness = new RenderHarness().WithLayout("{{ a | nope }}\n{{ b | nope }}");
        Assert.That(Unknown(harness).Select(p => p.Path), Is.EqualTo(new[] { "layouts/t.liquid:1", "layouts/t.liquid:2" }));
    }

    [Test]
    public async Task Validate_prints_it_and_exits_0()
    {
        using var harness = new RenderHarness().WithLayout("{{ x | saf_url }}");

        var run = await CliRunner.RunAsync("validate", harness.Theme.Root);

        Assert.That(run.ExitCode, Is.EqualTo(0));
        Assert.That(run.StdoutLines, Does.Contain("layouts/t.liquid:1: template.unknown_filter: warning: \"saf_url\" isn't a filter, so it does nothing: the value is written unchanged. Did you mean \"safe_url\"?"));
    }

    // NameSuggestion

    [TestCase("saf_url", "safe_url")]
    [TestCase("upcsae", "upcase")]
    [TestCase("UPCASE", "upcase")]
    [TestCase("mony", "money")]
    [TestCase("formatVerson", "formatVersion")]
    [TestCase("x", null)]
    [TestCase("frobnicate", null)]
    [TestCase("upcase", null)]
    public void Closest_name(string name, string? expected)
    {
        Assert.That(NameSuggestion.Closest(name, ["upcase", "downcase", "safe_url", "asset_url", "money", "number", "formatVersion"]), Is.EqualTo(expected));
    }

    [Test]
    public void Two_equally_close_names_suggest_neither()
    {
        Assert.That(NameSuggestion.Closest("cat", ["bat", "hat"]), Is.Null);
    }
}