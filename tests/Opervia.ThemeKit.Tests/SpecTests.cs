using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// AGENTS.md §8, slice 9: <c>spec/theme-format.md</c> documents every key, tag, filter and problem code.
/// These tests read the code, so anything added later without documentation fails here.
/// </summary>
public partial class SpecTests
{
    // Git may check the file out with CRLF line endings (core.autocrlf); the checks below work on lines.
    private static readonly string Spec = File.ReadAllText(Path.Combine(
        typeof(SpecTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepoRoot").Value!,
        "spec", "theme-format.md")).Replace("\r\n", "\n", StringComparison.Ordinal);

    // Problem codes

    private static IEnumerable<string> CodesInCode() =>
        typeof(ProblemCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!);

    private static IEnumerable<string> CodesInSpec()
    {
        var start = Spec.IndexOf("\n## Problems\n", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), "the spec has a \"## Problems\" section");
        var end = Spec.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        return CodeRow().Matches(Spec[start..(end < 0 ? Spec.Length : end)]).Select(m => m.Groups["code"].Value).ToList();
    }

    [Test]
    public void Every_problem_code_has_a_row_in_the_spec()
    {
        Assert.That(CodesInCode().Except(CodesInSpec()), Is.Empty);
    }

    [Test]
    public void The_spec_lists_no_code_that_does_not_exist()
    {
        Assert.That(CodesInSpec().Except(CodesInCode()), Is.Empty);
    }

    [Test]
    public void Each_code_has_one_row()
    {
        Assert.That(CodesInSpec().GroupBy(c => c).Where(g => g.Count() > 1).Select(g => g.Key), Is.Empty);
    }

    // JSON keys

    /// <summary>The files the format defines: theme.json, component schemas, data schemas, layout front matter and site.json.</summary>
    private static readonly Type[] FormatRoots = [typeof(ThemeManifest), typeof(ComponentSchema), typeof(DataSchema), typeof(LayoutFrontMatter), typeof(SiteConfig)];

    private static IEnumerable<string> KeysInCode()
    {
        var seen = new HashSet<Type>();
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        var pending = new Queue<Type>(FormatRoots);
        while (pending.TryDequeue(out var type))
        {
            if (!seen.Add(type))
            {
                continue;
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(p => p.CanWrite))
            {
                keys.Add(JsonNamingPolicy.CamelCase.ConvertName(property.Name));
                foreach (var model in ModelTypes(property.PropertyType))
                {
                    pending.Enqueue(model);
                }
            }
        }

        return keys;

        // Format records reached through a property, also inside dictionaries, lists and Nullable<T>.
        static IEnumerable<Type> ModelTypes(Type type) =>
            type.Assembly == typeof(ThemeManifest).Assembly && type.IsClass
                ? [type]
                : type.GetGenericArguments().SelectMany(ModelTypes);
    }

    [Test]
    public void Key_discovery_reaches_nested_models()
    {
        // Guards the test above: tokens → TokenDefinition, fields → FieldDefinition, data → LayoutDataSource.
        Assert.That(KeysInCode(), Is.SupersetOf(new[] { "formatVersion", "options", "alt", "pageSize", "contrast", "required", "item", "key" }));
    }

    [Test]
    public void The_data_field_types_table_lists_exactly_the_data_field_types()
    {
        var section = Section("Data schemas");
        var table = section[section.IndexOf("| Type | Value |", StringComparison.Ordinal)..];
        var types = table.Split('\n').Skip(2).TakeWhile(line => line.StartsWith('|'))
            .Select(line => line.Split('|')[1].Trim().Trim('`'));

        Assert.That(types, Is.EquivalentTo(DataSchemaFile.Types));
    }

    [Test]
    public void Every_key_is_documented()
    {
        Assert.That(KeysInCode().Where(key => !Spec.Contains($"`{key}`", StringComparison.Ordinal)), Is.Empty);
    }

    // Tags and filters, registered inside the engine adapter. Read by reflection so this assembly never
    // references the engine (ArchitectureTests); the adapter's own names are the source of truth.

    private static readonly Assembly Rendering = typeof(ThemeRenderer).Assembly;

    private static IEnumerable<string> TagsInCode() =>
        Rendering.GetType("Opervia.ThemeKit.Rendering.FluidEngine.FluidTags", throwOnError: true)!
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!);

    private static IEnumerable<string> FiltersInCode()
    {
        var register = Rendering.GetType("Opervia.ThemeKit.Rendering.FluidEngine.FluidFilters", throwOnError: true)!
            .GetMethod("Register", BindingFlags.Public | BindingFlags.Static)!;
        var collectionType = register.GetParameters().Single().ParameterType;
        var filters = Activator.CreateInstance(collectionType, 16)!;
        register.Invoke(null, [filters]);
        foreach (var entry in (IEnumerable)filters)
        {
            yield return (string)entry.GetType().GetProperty("Key")!.GetValue(entry)!;
        }
    }

    private static string Section(string heading)
    {
        var start = Spec.IndexOf($"\n### {heading}\n", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0), $"the spec has a \"### {heading}\" section");
        var end = Spec.IndexOf("\n#", start + 1, StringComparison.Ordinal);
        return Spec[start..(end < 0 ? Spec.Length : end)];
    }

    [Test]
    public void Every_custom_tag_has_a_row_in_the_tags_table()
    {
        var tags = Section("Tags");
        Assert.That(TagsInCode(), Is.Not.Empty);
        Assert.That(TagsInCode().Where(tag => !Regex.IsMatch(tags, $@"^\| `\{{% {Regex.Escape(tag)}[ %]", RegexOptions.Multiline)), Is.Empty);
    }

    [Test]
    public void Every_custom_filter_has_a_row_in_the_filters_table()
    {
        var filters = Section("Filters");
        Assert.That(FiltersInCode(), Is.SupersetOf(new[] { "money", ThemeRenderer.SafeUrlFilter }));
        Assert.That(FiltersInCode().Where(filter => !filters.Contains($"| `{filter}` |", StringComparison.Ordinal)), Is.Empty);
    }

    [Test]
    public void The_filters_table_lists_only_custom_filters()
    {
        var documented = Regex.Matches(Section("Filters"), @"^\| `(?<name>[a-z_]+)` \|", RegexOptions.Multiline).Select(m => m.Groups["name"].Value);
        Assert.That(documented.Except(FiltersInCode()), Is.Empty);
    }

    // Links

    /// <summary>GitHub's heading anchors: lowercase, punctuation dropped, spaces to hyphens, repeats numbered -1, -2….</summary>
    private static HashSet<string> Anchors()
    {
        var anchors = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match heading in Regex.Matches(Spec, @"^#{1,6} (?<text>.+?)\s*$", RegexOptions.Multiline))
        {
            var slug = Regex.Replace(heading.Groups["text"].Value.ToLowerInvariant(), @"[^a-z0-9 _-]", "").Replace(' ', '-');
            var anchor = slug;
            for (var n = 1; !anchors.Add(anchor); n++)
            {
                anchor = $"{slug}-{n}";
            }
        }

        return anchors;
    }

    [Test]
    public void Every_link_within_the_spec_has_a_heading()
    {
        var anchors = Anchors();
        Assert.That(anchors, Does.Contain("site-values").And.Contain("site-values-1").And.Contain("themejson"));
        var links = Regex.Matches(Spec, @"\]\(#(?<anchor>[^)]+)\)").Select(m => m.Groups["anchor"].Value);
        Assert.That(links.Where(link => !anchors.Contains(link)).Distinct(), Is.Empty);
    }

    [GeneratedRegex(@"^\| `(?<code>[a-z]+\.[a-z_]+)` \|", RegexOptions.Multiline)]
    private static partial Regex CodeRow();
}
