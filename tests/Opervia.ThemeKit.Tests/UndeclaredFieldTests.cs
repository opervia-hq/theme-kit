using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary><c>template.undeclared_field</c> (decision 0006): template reads checked against data schemas.</summary>
public class UndeclaredFieldTests
{
    private const string ListLayout = "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"list\" } }\n---\n";
    private const string RecordLayout = "---\n{ \"data\": { \"source\": \"inventory\", \"mode\": \"record\", \"key\": \"slug\" } }\n---\n";

    /// <summary>A record with an object, a list of images and a list of objects.</summary>
    private const string NestedSchema = """
        { "name": "inventory", "key": "slug",
          "fields": {
            "slug": { "type": "text", "required": true },
            "model": { "type": "text" },
            "price": { "type": "number" },
            "address": { "type": "object", "fields": { "city": { "type": "text" } } },
            "photos": { "type": "list", "item": { "type": "image" } },
            "rooms": { "type": "list", "item": { "type": "object", "fields": { "name": { "type": "text" } } } } } }
        """;

    private static (string Path, string Code)[] Undeclared(RenderHarness harness) => harness.CompileProblems()
        .Where(p => p.Code == ProblemCodes.TemplateUndeclaredField).Select(p => (p.Path, p.Code)).ToArray();

    private static string[] Messages(RenderHarness harness) => harness.CompileProblems()
        .Where(p => p.Code == ProblemCodes.TemplateUndeclaredField).Select(p => p.Message).ToArray();

    private static RenderHarness Layout(string frontMatter, string body, string? schema = null)
    {
        var harness = new RenderHarness().WithLayout(frontMatter + body);
        return schema is null ? harness : harness.With("data/inventory.schema.json", schema);
    }

    [Test]
    public void A_record_layout_reading_an_undeclared_field_warns_with_the_line()
    {
        using var harness = Layout(RecordLayout, "{{ record.model }}\n{{ record.colour }}");

        Assert.That(Undeclared(harness), Is.EqualTo(new[] { ("layouts/t.liquid:5", ProblemCodes.TemplateUndeclaredField) }));
        Assert.That(Messages(harness).Single(), Is.EqualTo("\"colour\" isn't a field of the \"inventory\" list: data/inventory.schema.json doesn't declare it. Declare it there, or fix the name."));
    }

    [Test]
    public void The_warning_blocks_nothing()
    {
        using var harness = Layout(RecordLayout, "{{ record.colour }}");

        var check = ThemeCheck.Run(harness.Theme.Root, TestEngine.Instance);

        Assert.That(check.Problems.Single().Severity, Is.EqualTo(ProblemSeverity.Warning));
        Assert.That((check.IsValid, check.Renderer is not null), Is.EqualTo((true, true)));
    }

    [TestCase("{{ record.model }}{{ record.price | money }}{{ record['slug'] }}", TestName = "Declared_fields_are_silent(record)")]
    [TestCase("{% if record.price > 0 %}{{ record.model | upcase }}{% endif %}", TestName = "Declared_fields_are_silent(conditions and filters)")]
    [TestCase("{{ record.model.size }}{{ record.price.foo }}", TestName = "Declared_fields_are_silent(below a simple value)")]
    [TestCase("{% assign k = 'colour' %}{{ record[k] }}{{ record[k].x }}", TestName = "Declared_fields_are_silent(dynamic access)")]
    [TestCase("{% assign v = record %}{{ v.colour }}", TestName = "Declared_fields_are_silent(assigned variable)")]
    [TestCase("{% capture record %}x{% endcapture %}{{ record.colour }}", TestName = "Declared_fields_are_silent(captured over)")]
    [TestCase("{% comment %}{{ record.colour }}{% endcomment %}{% raw %}{{ record.colour }}{% endraw %}", TestName = "Declared_fields_are_silent(comment and raw)")]
    [TestCase("{{ records.colour }}{{ fields.colour }}{{ site.colour }}", TestName = "Declared_fields_are_silent(variables a record layout doesn't have)")]
    public void Record_layout_reads_that_are_declared_or_not_checked(string body)
    {
        using var harness = Layout(RecordLayout, body);
        Assert.That(Undeclared(harness), Is.Empty);
    }

    [TestCase("{{ records[0].colour }}", TestName = "List_layout_reads_are_checked(number index)")]
    [TestCase("{{ records.first.colour }}", TestName = "List_layout_reads_are_checked(first)")]
    [TestCase("{{ records.last.colour }}", TestName = "List_layout_reads_are_checked(last)")]
    [TestCase("{% for v in records %}{{ v.colour }}{% endfor %}", TestName = "List_layout_reads_are_checked(loop variable)")]
    [TestCase("{% for v in records limit: 2 %}{% for w in records %}{{ w.colour }}{% endfor %}{% endfor %}", TestName = "List_layout_reads_are_checked(nested loops)")]
    [TestCase("{% tablerow v in records %}{{ v.colour }}{% endtablerow %}", TestName = "List_layout_reads_are_checked(tablerow)")]
    [TestCase("{{ records.colour }}", TestName = "List_layout_reads_are_checked(name on the list)")]
    public void List_layout_reads_are_checked(string body)
    {
        using var harness = Layout(ListLayout, body);
        Assert.That(Undeclared(harness), Has.Length.EqualTo(1));
    }

    [TestCase("{{ records.size }}{{ records[0].model }}{% for v in records %}{{ v.price }}{% endfor %}", TestName = "List_layout_reads_that_are_fine(declared)")]
    [TestCase("{% for v in records %}{% endfor %}{{ v.colour }}", TestName = "List_layout_reads_that_are_fine(loop variable after the loop)")]
    [TestCase("{% for v in records %}{% else %}{{ v.colour }}{% endfor %}", TestName = "List_layout_reads_that_are_fine(loop variable in else)")]
    [TestCase("{% for v in (1..3) %}{{ v.colour }}{% endfor %}", TestName = "List_layout_reads_that_are_fine(loop over a range)")]
    [TestCase("{% for v in records %}{{ forloop.index }}{% endfor %}", TestName = "List_layout_reads_that_are_fine(forloop)")]
    [TestCase("{{ record.colour }}", TestName = "List_layout_reads_that_are_fine(record in a list layout)")]
    public void List_layout_reads_that_are_fine(string body)
    {
        using var harness = Layout(ListLayout, body);
        Assert.That(Undeclared(harness), Is.Empty);
    }

    [Test]
    public void A_layout_without_a_schema_is_not_checked()
    {
        using var harness = Layout("---\n{ \"data\": { \"source\": \"other\", \"mode\": \"list\" } }\n---\n", "{{ records[0].colour }}");

        var codes = ThemeCheck.Run(harness.Theme.Root, TestEngine.Instance).Problems.Select(p => p.Code);

        Assert.That(codes, Is.EqualTo(new[] { ProblemCodes.DataMissingSchema }));
    }

    [Test]
    public void A_snippet_is_checked_through_its_render_argument()
    {
        // The harness's home layout renders card with record: record inside a loop over records.
        using var harness = new RenderHarness().With("snippets/card.liquid", "{{ record.model }}{{ record.colour }}");
        Assert.That(Undeclared(harness), Is.EqualTo(new[] { ("snippets/card.liquid:1", ProblemCodes.TemplateUndeclaredField) }));
    }

    [TestCase("{% render 'card' for records as car %}", TestName = "Render_aliases_bind(for as)")]
    [TestCase("{% render 'card' with records[0] as car %}", TestName = "Render_aliases_bind(with as)")]
    [TestCase("{% for r in records %}{% render 'card', car: r %}{% endfor %}", TestName = "Render_aliases_bind(argument)")]
    public void Render_aliases_bind(string body)
    {
        using var harness = Layout(ListLayout, body).With("snippets/card.liquid", "{{ car.model }}{{ car.colour }}");
        Assert.That(Undeclared(harness), Is.EqualTo(new[] { ("snippets/card.liquid:1", ProblemCodes.TemplateUndeclaredField) }));
    }

    [Test]
    public void A_snippet_sees_only_its_arguments()
    {
        // render isolates the snippet: the layout's record isn't the snippet's record.
        using var harness = Layout(RecordLayout, "{% render 'card' %}").With("snippets/card.liquid", "{{ record.colour }}")
            .With("layouts/home.liquid", "<p></p>");
        Assert.That(Undeclared(harness), Is.Empty);
    }

    [Test]
    public void A_section_is_checked_through_its_argument()
    {
        using var harness = Layout(ListLayout, "{% for r in records %}{% section 'hero', vehicle: r %}{% endfor %}")
            .With("components/hero/hero.liquid", "<h1>{{ fields.headline }}</h1>\n{{ vehicle.model }}{{ vehicle.colour }}");
        Assert.That(Undeclared(harness), Is.EqualTo(new[] { ("components/hero/hero.liquid:2", ProblemCodes.TemplateUndeclaredField) }));
    }

    [Test]
    public void A_section_sees_its_callers_record()
    {
        using var harness = Layout(RecordLayout, "{% section 'hero' %}")
            .With("components/hero/hero.liquid", "{{ record.colour }}");
        Assert.That(Undeclared(harness), Is.EqualTo(new[] { ("components/hero/hero.liquid:1", ProblemCodes.TemplateUndeclaredField) }));
    }

    [Test]
    public void Bindings_flow_through_a_section_into_a_snippet()
    {
        using var harness = Layout(RecordLayout, "{% section 'hero', vehicle: record %}")
            .With("components/hero/hero.liquid", "{% render 'card', car: vehicle %}")
            .With("snippets/card.liquid", "{{ car.colour }}");
        Assert.That(Undeclared(harness), Is.EqualTo(new[] { ("snippets/card.liquid:1", ProblemCodes.TemplateUndeclaredField) }));
    }

    [Test]
    public void A_snippet_rendering_itself_ends()
    {
        using var harness = Layout(RecordLayout, "{% render 'card', car: record %}")
            .With("snippets/card.liquid", "{{ car.colour }}{% if false %}{% render 'card', car: car %}{% endif %}");
        Assert.That(Undeclared(harness), Has.Length.EqualTo(1));
    }

    [TestCase("{{ record.address.city }}{{ record.photos[0].url }}{{ record.photos.first.alt }}{{ record.photos.size }}{{ record.rooms[0].name }}", 0, TestName = "Nested_reads(declared)")]
    [TestCase("{% for p in record.photos %}{{ p.url }}{{ p.width }}{% endfor %}{% for room in record.rooms %}{{ room.name }}{% endfor %}", 0, TestName = "Nested_reads(declared in loops)")]
    [TestCase("{{ record.address.zip }}", 1, TestName = "Nested_reads(object field)")]
    [TestCase("{{ record.photos[0].caption }}", 1, TestName = "Nested_reads(image part)")]
    [TestCase("{% for p in record.photos %}{{ p.title }}{% endfor %}", 1, TestName = "Nested_reads(image part in a loop)")]
    [TestCase("{% for room in record.rooms %}{{ room.size }}{% endfor %}", 1, TestName = "Nested_reads(object in a list)")]
    [TestCase("{{ record.photos.url }}", 1, TestName = "Nested_reads(name on a list)")]
    public void Nested_reads(string body, int warnings)
    {
        using var harness = Layout(RecordLayout, body, NestedSchema);
        Assert.That(Undeclared(harness), Has.Length.EqualTo(warnings));
    }

    [Test]
    public void Nested_messages_say_where_in_the_record()
    {
        using var harness = Layout(RecordLayout, "{{ record.address.zip }}\n{{ record.photos[0].caption }}\n{{ record.photos.url }}", NestedSchema);

        Assert.That(Messages(harness), Is.EqualTo(new[]
        {
            "\"zip\" isn't a field of \"address\" in the \"inventory\" list: data/inventory.schema.json doesn't declare it. Declare it there, or fix the name.",
            "\"caption\" isn't part of an image (\"photos[]\" in the \"inventory\" list): an image has url, alt, width and height.",
            "\"url\" read from \"photos\" in the \"inventory\" list, which is a list: read an item (a loop, [0], first or last), or size.",
        }));
    }

    [Test]
    public void One_warning_per_line_and_name()
    {
        using var harness = Layout(RecordLayout, "{{ record.colour }}{{ record.colour | upcase }}\n{{ record.colour }}");
        Assert.That(Undeclared(harness).Select(p => p.Path), Is.EqualTo(new[] { "layouts/t.liquid:4", "layouts/t.liquid:5" }));
    }

    [Test]
    public async Task Validate_prints_the_warning_and_exits_0()
    {
        using var harness = Layout(RecordLayout, "{{ record.colour }}");

        var result = await CliRunner.RunAsync("validate", harness.Theme.Root);

        Assert.That(result.ExitCode, Is.EqualTo(0));
        Assert.That(result.Stdout, Does.Contain("layouts/t.liquid:4: template.undeclared_field: warning: \"colour\""));
    }

    // The analysis behind it (engine level).

    private static readonly ITemplateEngine Engine = TestEngine.Instance;

    private static TemplateAnalysis Analyze(string text) =>
        Engine.Analyze(Engine.Compile(new TemplateSource("layouts/t.liquid", text)).Template!);

    [Test]
    public void Analysis_lists_reads_with_loop_variables_expanded()
    {
        var analysis = Analyze("{{ record.a }}\n{% for v in records %}{{ v.b }}{{ v.photos[2].url }}{% endfor %}\n{{ record['c'] }}{{ record[k].d }}{{ x }}");

        Assert.That(analysis.DataReads.Select(r => (string.Join('/', r.Path), r.Line)), Is.EqualTo(new[]
        {
            ("record/a", (int?)1), ("records/[]/b", 2), ("records/[]/photos/[]/url", 2), ("record/c", 3),
        }));
    }

    [Test]
    public void Analysis_lists_what_sections_and_snippets_are_passed()
    {
        var analysis = Analyze("{% for v in records %}{% section 'hero', id: 'a', car: v, n: 3 %}{% render 'card', car: v.model, k: 'x' %}{% endfor %}{% render 'list' for records as item %}{% render 'one' with record %}");

        Assert.That(analysis.Sections.Single().Bindings!.ToDictionary(p => p.Key, p => string.Join('/', p.Value)), Is.EqualTo(new Dictionary<string, string> { ["car"] = "records/[]" }));
        Assert.That(analysis.Snippets.Select(s => (s.Name, string.Join(",", s.Bindings!.Select(b => $"{b.Key}={string.Join('/', b.Value)}")))), Is.EqualTo(new[]
        {
            ("card", "car=records/[]/model"), ("list", "item=records/[]"), ("one", "one=record"),
        }));
    }
}
