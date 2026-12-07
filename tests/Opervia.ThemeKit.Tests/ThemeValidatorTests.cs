using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// One test per problem code. Each starts from <see cref="ValidTheme"/>, introduces one defect and
/// asserts the exact (path, code) list, so removing the check makes the test fail.
/// Loader codes (theme.missing_manifest, theme.invalid_json, unreadable front matter) are covered in <see cref="ThemeLoaderTests"/>.
/// </summary>
public class ThemeValidatorTests
{
    private const string Head = """ "formatVersion": 1, "name": "t", "version": "0.1.0" """;

    private const string Tokens = """
        "color.primary": { "type": "color",  "default": "#C8102E" },
        "radius.card":   { "type": "length", "default": "8px" },
        "font.heading":  { "type": "font",   "options": ["Inter", "Open Sans"], "default": "Inter" },
        "density":       { "type": "choice", "options": ["compact", "comfortable"], "default": "comfortable" }
        """;

    private const string Defaults = """ "hero": { "variant": "split", "fields": { "headline": "Hi" } } """;

    private const string Variants = """ "split", "full-bleed" """;

    private const string Fields = """
        "headline": { "type": "text", "maxLength": 70, "default": "Welcome" },
        "style":    { "type": "choice", "options": ["light", "dark"] }
        """;

    private const string HomeLayout = """
        ---
        { "data": { "source": "inventory", "mode": "list", "pageSize": 24 } }
        ---
        {% theme_styles %}
        {% section "hero" %}
        """;

    private static string Manifest(string head = Head, string tokens = Tokens, string defaults = Defaults) =>
        $$"""{ {{head}}, "tokens": { {{tokens}} }, "defaults": { {{defaults}} } }""";

    /// <summary>
    /// The hero schema with <paramref name="fields"/>. Unless they define <c>headline</c> themselves, a valid
    /// <c>headline</c> is kept, because the manifest's <c>defaults.hero.fields.headline</c> needs it (defaults.unknown_field).
    /// </summary>
    private static string HeroSchema(string name = "hero", string variants = Variants, string fields = Fields) =>
        $$"""{ "name": "{{name}}", "variants": [ {{variants}} ], "fields": { {{(fields.Contains("\"headline\"", StringComparison.Ordinal) ? fields : $"\"headline\": {{ \"type\": \"text\" }}, {fields}")}} } }""";

    private static string FrontMatter(string data) => $"---\n{{ \"data\": {data} }}\n---\n<p></p>\n";

    private static TempTheme ValidTheme() => new TempTheme()
        .With("theme.json", Manifest())
        .With("layouts/home.liquid", HomeLayout)
        .With("components/hero/hero.liquid", "<h1>{{ fields.headline }}</h1>")
        .With("components/hero/hero.schema.json", HeroSchema())
        .With("data/inventory.schema.json", InventorySchema);

    private const string InventorySchema = """{ "name": "inventory", "key": "slug", "fields": { "slug": { "type": "text", "required": true } } }""";

    private static (string Path, string Code)[] Problems(TempTheme theme) =>
        ThemeValidator.Validate(ThemeLoader.Load(theme.Root)).Select(p => (p.Path, p.Code)).ToArray();

    private static void AssertProblems(TempTheme theme, params (string Path, string Code)[] expected) =>
        Assert.That(Problems(theme), Is.EqualTo(expected));

    [Test]
    public void Valid_theme_has_no_problems()
    {
        using var theme = ValidTheme();
        AssertProblems(theme);
    }

    [Test]
    public void Basic_fixture_has_no_problems()
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "basic-theme");
        Assert.That(ThemeValidator.Validate(ThemeLoader.Load(path)), Is.Empty);
    }

    // theme.*

    [Test]
    public void Theme_missing_layouts()
    {
        using var theme = ValidTheme();
        File.Delete(Path.Combine(theme.Root, "layouts", "home.liquid"));
        AssertProblems(theme, ("layouts", ProblemCodes.ThemeMissingLayouts));
    }

    [Test]
    public void Theme_missing_layouts_is_not_reported_when_the_only_layout_is_unreadable()
    {
        using var theme = ValidTheme().With("layouts/home.liquid", "---\n{\n");
        AssertProblems(theme, ("layouts/home.liquid:1", ProblemCodes.LayoutInvalidFrontMatter));
    }

    [TestCase(""" "formatVersion": 1, "version": "0.1.0" """, TestName = "Theme_missing_property(name)")]
    [TestCase(""" "formatVersion": 1, "name": " ", "version": "0.1.0" """, TestName = "Theme_missing_property(blank name)")]
    [TestCase(""" "formatVersion": 1, "name": "t" """, TestName = "Theme_missing_property(version)")]
    public void Theme_missing_property(string head)
    {
        using var theme = ValidTheme().With("theme.json", Manifest(head));
        AssertProblems(theme, ("theme.json", ProblemCodes.ThemeMissingProperty));
    }

    [TestCase(""" "formatVersion": 2, "name": "t", "version": "0.1.0" """, TestName = "Theme_unsupported_format_version(2)")]
    [TestCase(""" "name": "t", "version": "0.1.0" """, TestName = "Theme_unsupported_format_version(missing)")]
    public void Theme_unsupported_format_version(string head)
    {
        using var theme = ValidTheme().With("theme.json", Manifest(head));
        AssertProblems(theme, ("theme.json", ProblemCodes.ThemeUnsupportedFormatVersion));
    }

    // token.*

    [TestCase("Color.Primary", TestName = "Token_invalid_name(uppercase)")]
    [TestCase("color_primary", TestName = "Token_invalid_name(underscore)")]
    [TestCase("color..primary", TestName = "Token_invalid_name(empty part)")]
    public void Token_invalid_name(string name)
    {
        using var theme = ValidTheme().With("theme.json", Manifest(tokens: $$""" "{{name}}": { "type": "color", "default": "#fff" } """));
        AssertProblems(theme, ("theme.json", ProblemCodes.TokenInvalidName));
    }

    [TestCase(""" "type": "colour", "default": "#fff" """, TestName = "Token_invalid_type(unknown)")]
    [TestCase(""" "default": "#fff" """, TestName = "Token_invalid_type(missing)")]
    public void Token_invalid_type(string definition)
    {
        using var theme = ValidTheme().With("theme.json", Manifest(tokens: $$""" "color.primary": { {{definition}} } """));
        AssertProblems(theme, ("theme.json", ProblemCodes.TokenInvalidType));
    }

    [Test]
    public void Token_missing_default()
    {
        using var theme = ValidTheme().With("theme.json", Manifest(tokens: """ "color.primary": { "type": "color" } """));
        AssertProblems(theme, ("theme.json", ProblemCodes.TokenMissingDefault));
    }

    [TestCase(""" "type": "choice", "options": ["compact", "comfortable"], "default": "roomy" """, TestName = "Token_default_not_in_options(choice)")]
    [TestCase(""" "type": "choice", "default": "roomy" """, TestName = "Token_default_not_in_options(choice without options)")]
    [TestCase(""" "type": "font", "options": ["Inter"], "default": "Arial" """, TestName = "Token_default_not_in_options(font)")]
    public void Token_default_not_in_options(string definition)
    {
        using var theme = ValidTheme().With("theme.json", Manifest(tokens: $$""" "density": { {{definition}} } """));
        AssertProblems(theme, ("theme.json", ProblemCodes.TokenDefaultNotInOptions));
    }

    [TestCase("color", "red", TestName = "Token_invalid_default(named color)")]
    [TestCase("color", "#12345", TestName = "Token_invalid_default(5 hex digits)")]
    [TestCase("color", "#fff\\n", TestName = "Token_invalid_default(trailing newline)")]
    [TestCase("length", "8", TestName = "Token_invalid_default(length without unit)")]
    [TestCase("length", "8pt", TestName = "Token_invalid_default(unsupported unit)")]
    [TestCase("font", "x</style><script>", TestName = "Token_invalid_default(markup in font)")]
    [TestCase("font", "Inter; color: red", TestName = "Token_invalid_default(css in font)")]
    public void Token_invalid_default(string type, string value)
    {
        using var theme = ValidTheme().With("theme.json", Manifest(tokens: $$""" "t": { "type": "{{type}}", "default": "{{value}}" } """));
        AssertProblems(theme, ("theme.json", ProblemCodes.TokenInvalidDefault));
    }

    [Test]
    public void Token_invalid_option()
    {
        using var theme = ValidTheme().With("theme.json", Manifest(tokens: """ "density": { "type": "choice", "options": ["compact", "a}</style>"], "default": "compact" } """));
        AssertProblems(theme, ("theme.json", ProblemCodes.TokenInvalidOption));
    }

    [TestCase(""" "type": "choice", "options": ["compact", { "name": "comfortable" }], "default": "compact" """, TestName = "Token_invalid_option(choice object)")]
    [TestCase(""" "type": "font", "options": [{ "name": "a\"b" }], "default": "Inter" """, TestName = "Token_invalid_option(font object name)")]
    [TestCase(""" "type": "font", "options": [{ "name": "" }, "Inter"], "default": "Inter" """, TestName = "Token_invalid_option(empty font name)")]
    public void Token_invalid_option_in_objects(string definition)
    {
        using var theme = ValidTheme().With("theme.json", Manifest(tokens: $$""" "t": { {{definition}} } """));
        Assert.That(Problems(theme), Does.Contain(("theme.json", ProblemCodes.TokenInvalidOption)));
        Assert.That(Problems(theme).Select(p => p.Code), Has.None.EqualTo(ProblemCodes.TokenInvalidFontOption));
    }

    // Fonts (spec "Fonts")

    private const string FontFile = "assets/fonts/oswald-700.woff2";

    private static TempTheme FontTheme(string option, string @default = "Oswald") => ValidTheme()
        .With(FontFile, "woff2")
        .With("assets/fonts/readme.txt", "not a font")
        .With("theme.json", Manifest(tokens: $$""" "font.heading": { "type": "font", "options": [ {{option}}, "Inter" ], "default": "{{@default}}" } """));

    [TestCase(""" { "name": "Oswald" } """, TestName = "Font_option_is_valid(name only)")]
    [TestCase(""" { "name": "Oswald", "fallback": "serif", "files": [] } """, TestName = "Font_option_is_valid(no files)")]
    [TestCase(""" { "name": "Oswald", "fallback": "monospace", "files": [ { "path": "fonts/oswald-700.woff2", "weight": 700, "style": "italic" } ] } """, TestName = "Font_option_is_valid(every key)")]
    [TestCase(""" { "name": "Oswald", "files": [ { "path": "fonts/oswald-700.woff2", "weight": 1 }, { "path": "fonts/oswald-700.woff2", "weight": 1000 } ] } """, TestName = "Font_option_is_valid(weight bounds)")]
    public void Font_option_is_valid(string option)
    {
        using var theme = FontTheme(option);
        AssertProblems(theme);
    }

    [TestCase(""" { "fallback": "serif" } """, "Inter", TestName = "Token_invalid_font_option(no name)")]
    [TestCase(""" { "name": "Oswald", "fallback": "cursive" } """, "Oswald", TestName = "Token_invalid_font_option(unknown fallback)")]
    [TestCase(""" { "name": "Oswald", "fallback": "Sans-Serif" } """, "Oswald", TestName = "Token_invalid_font_option(fallback case)")]
    [TestCase(""" { "name": "Oswald", "files": [ { "path": "fonts/oswald-700.woff2", "weight": 0 } ] } """, "Oswald", TestName = "Token_invalid_font_option(weight 0)")]
    [TestCase(""" { "name": "Oswald", "files": [ { "path": "fonts/oswald-700.woff2", "weight": 1001 } ] } """, "Oswald", TestName = "Token_invalid_font_option(weight 1001)")]
    [TestCase(""" { "name": "Oswald", "files": [ { "path": "fonts/oswald-700.woff2", "style": "oblique" } ] } """, "Oswald", TestName = "Token_invalid_font_option(style)")]
    public void Token_invalid_font_option(string option, string @default)
    {
        using var theme = FontTheme(option, @default);
        AssertProblems(theme, ("theme.json", ProblemCodes.TokenInvalidFontOption));
    }

    [TestCase("fonts/missing.woff2", TestName = "Token_missing_font_file(missing)")]
    [TestCase("fonts/readme.txt", TestName = "Token_missing_font_file(not woff2)")]
    [TestCase("assets/fonts/oswald-700.woff2", TestName = "Token_missing_font_file(assets prefix)")]
    [TestCase("/fonts/oswald-700.woff2", TestName = "Token_missing_font_file(leading slash)")]
    [TestCase("fonts\\\\oswald-700.woff2", TestName = "Token_missing_font_file(backslash)")]
    [TestCase("fonts/../fonts/oswald-700.woff2", TestName = "Token_missing_font_file(dot dot inside)")]
    [TestCase("../theme.json", TestName = "Token_missing_font_file(outside assets)")]
    [TestCase("../layouts/home.woff2", TestName = "Token_missing_font_file(outside with woff2)")]
    [TestCase("fonts/OSWALD-700.woff2", TestName = "Token_missing_font_file(letter case)")]
    [TestCase("", TestName = "Token_missing_font_file(empty)")]
    public void Token_missing_font_file(string path)
    {
        using var theme = FontTheme($$""" { "name": "Oswald", "files": [ { "path": "{{path}}" } ] } """);
        AssertProblems(theme, ("theme.json", ProblemCodes.TokenMissingFontFile));
    }

    [Test]
    public void Token_missing_font_file_without_a_path()
    {
        using var theme = FontTheme(""" { "name": "Oswald", "files": [ { "weight": 700 } ] } """);
        AssertProblems(theme, ("theme.json", ProblemCodes.TokenMissingFontFile));
    }

    [TestCase(""" 5 """, TestName = "Font_option_of_the_wrong_kind_is_invalid_json(number)")]
    [TestCase(""" null """, TestName = "Font_option_of_the_wrong_kind_is_invalid_json(null)")]
    [TestCase(""" ["Oswald"] """, TestName = "Font_option_of_the_wrong_kind_is_invalid_json(array)")]
    [TestCase(""" { "name": "Oswald", "files": [ { "path": "fonts/oswald-700.woff2", "weight": "700" } ] } """, TestName = "Font_option_of_the_wrong_kind_is_invalid_json(weight as text)")]
    [TestCase(""" { "name": "Oswald", "name": "Other" } """, TestName = "Font_option_of_the_wrong_kind_is_invalid_json(duplicate key)")]
    public void Font_option_of_the_wrong_kind_is_invalid_json(string option)
    {
        using var theme = FontTheme(option);
        Assert.That(Problems(theme).Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.ThemeInvalidJson }));
        AssertNoDotNetNames(theme);
    }

    /// <summary>Problem messages speak the format's language, never .NET's.</summary>
    private static void AssertNoDotNetNames(TempTheme theme)
    {
        var messages = ThemeValidator.Validate(ThemeLoader.Load(theme.Root)).Select(p => p.Message);
        Assert.That(messages, Has.None.Contains("System.").And.None.Contains("Opervia.").And.None.Contains("`1"));
    }

    [TestCase("#abc")]
    [TestCase("#AABBCC")]
    [TestCase("#aabbcc80")]
    public void Token_color_forms_are_accepted(string value)
    {
        using var theme = ValidTheme().With("theme.json", Manifest(tokens: $$""" "c": { "type": "color", "default": "{{value}}" } """));
        AssertProblems(theme);
    }

    [TestCase("0px")]
    [TestCase("1.5rem")]
    [TestCase("2em")]
    [TestCase("50%")]
    public void Token_length_forms_are_accepted(string value)
    {
        using var theme = ValidTheme().With("theme.json", Manifest(tokens: $$""" "l": { "type": "length", "default": "{{value}}" } """));
        AssertProblems(theme);
    }

    // defaults.*

    [Test]
    public void A_defaults_key_that_is_not_a_component_is_left_to_compiling()
    {
        // It may be a section id, which only compiling the templates finds: see ThemeRendererTests.Defaults_unknown_section.
        using var theme = ValidTheme().With("theme.json", Manifest(defaults: """ "footer": { "variant": "plain" } """));
        AssertProblems(theme);
    }

    [Test]
    public void Defaults_unknown_variant()
    {
        using var theme = ValidTheme().With("theme.json", Manifest(defaults: """ "hero": { "variant": "centered" } """));
        AssertProblems(theme, ("theme.json", ProblemCodes.DefaultsUnknownVariant));
    }

    [Test]
    public void Defaults_unknown_field()
    {
        using var theme = ValidTheme().With("theme.json", Manifest(defaults: """ "hero": { "fields": { "headline": "Hi", "headlnie": "Typo" } } """));

        var problems = ThemeValidator.Validate(ThemeLoader.Load(theme.Root));

        Assert.That(problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("theme.json", ProblemCodes.DefaultsUnknownField) }));
        Assert.That(problems[0].Severity, Is.EqualTo(ProblemSeverity.Warning), "a warning: the theme is still valid");
        Assert.That(problems[0].Message, Does.StartWith("defaults.hero.fields.headlnie: component \"hero\" has no field \"headlnie\" (its fields: headline, style)."));
    }

    [Test]
    public void Defaults_unknown_field_in_a_list_item()
    {
        using var theme = ValidTheme()
            .With("components/hero/hero.schema.json", HeroSchema(fields: """ "headline": { "type": "text" }, "nav": { "type": "list", "item": { "label": { "type": "text" }, "url": { "type": "link" } } } """))
            .With("theme.json", Manifest(defaults: """ "hero": { "fields": { "nav": [ { "label": "A", "url": "/" }, { "lable": "B", "url": "/b" } ] } } """));

        var problems = ThemeValidator.Validate(ThemeLoader.Load(theme.Root));

        Assert.That(problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("theme.json", ProblemCodes.DefaultsUnknownField) }));
        Assert.That(problems[0].Message, Does.StartWith("defaults.hero.fields.nav[1].lable: an item of \"nav\" in component \"hero\" has no field \"lable\" (item fields: label, url)."));
    }

    [Test]
    public void Defaults_with_declared_fields_have_no_problems()
    {
        using var theme = ValidTheme().With("theme.json", Manifest(defaults: """ "hero": { "variant": "split", "fields": { "headline": "Hi", "style": "light" } } """));
        AssertProblems(theme);
    }

    // component.*

    [Test]
    public void Component_missing_template()
    {
        using var theme = ValidTheme();
        File.Delete(Path.Combine(theme.Root, "components", "hero", "hero.liquid"));
        AssertProblems(theme, ("components/hero/hero.liquid", ProblemCodes.ComponentMissingTemplate));
    }

    [Test]
    public void Component_missing_schema()
    {
        using var theme = ValidTheme();
        File.Delete(Path.Combine(theme.Root, "components", "hero", "hero.schema.json"));
        AssertProblems(theme, ("components/hero/hero.schema.json", ProblemCodes.ComponentMissingSchema));
    }

    [Test]
    public void Component_missing_schema_is_not_reported_when_the_schema_is_unreadable()
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", "{");
        AssertProblems(theme, ("components/hero/hero.schema.json:1", ProblemCodes.ThemeInvalidJson));
    }

    [Test]
    public void Component_name_mismatch()
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(name: "banner"));
        AssertProblems(theme, ("components/hero/hero.schema.json", ProblemCodes.ComponentNameMismatch));
    }

    [Test]
    public void Component_missing_variants()
    {
        using var theme = ValidTheme()
            .With("theme.json", Manifest(defaults: """ "hero": { } """))
            .With("components/hero/hero.schema.json", HeroSchema(variants: ""));
        AssertProblems(theme, ("components/hero/hero.schema.json", ProblemCodes.ComponentMissingVariants));
    }

    [Test]
    public void Component_duplicate_variant()
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(variants: """ "split", "full-bleed", "split" """));
        AssertProblems(theme, ("components/hero/hero.schema.json", ProblemCodes.ComponentDuplicateVariant));
    }

    [TestCase(""" "type": "string" """, TestName = "Component_invalid_field_type(unknown)")]
    [TestCase(""" "default": "x" """, TestName = "Component_invalid_field_type(missing)")]
    public void Component_invalid_field_type(string definition)
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(fields: $$""" "headline": { {{definition}} } """));
        AssertProblems(theme, ("components/hero/hero.schema.json", ProblemCodes.ComponentInvalidFieldType));
    }

    [TestCase(""" "type": "choice" """, TestName = "Component_missing_options(none)")]
    [TestCase(""" "type": "choice", "options": [] """, TestName = "Component_missing_options(empty)")]
    public void Component_missing_options(string definition)
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(fields: $$""" "style": { {{definition}} } """));
        AssertProblems(theme, ("components/hero/hero.schema.json", ProblemCodes.ComponentMissingOptions));
    }

    // list fields

    private const string NavItem = """ "label": { "type": "text" }, "link": { "type": "link" } """;

    [TestCase(""" "maxItems": 8, "item": { NAV }, "default": [ { "label": "Inventory", "link": "/listing" } ] """, TestName = "List_field_is_valid(full)")]
    [TestCase(""" "item": { "label": { "type": "text" } } """, TestName = "List_field_is_valid(no maxItems or default)")]
    [TestCase(""" "maxItems": 1, "item": { "style": { "type": "choice", "options": ["a"] } } """, TestName = "List_field_is_valid(maxItems 1, choice item)")]
    public void List_field_is_valid(string definition)
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(fields: $$""" "nav": { "type": "list", {{definition.Replace("NAV", NavItem, StringComparison.Ordinal)}} } """));
        AssertProblems(theme);
    }

    [TestCase(""" "type": "list" """, TestName = "Component_missing_item(none)")]
    [TestCase(""" "type": "list", "item": { } """, TestName = "Component_missing_item(empty)")]
    public void Component_missing_item(string definition)
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(fields: $$""" "nav": { {{definition}} } """));
        AssertProblems(theme, ("components/hero/hero.schema.json", ProblemCodes.ComponentMissingItem));
    }

    [Test]
    public void Component_nested_list()
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(fields: """
            "nav": { "type": "list", "item": { "label": { "type": "text" }, "children": { "type": "list", "item": { "label": { "type": "text" } } } } }
            """));
        AssertProblems(theme, ("components/hero/hero.schema.json", ProblemCodes.ComponentNestedList));
    }

    [TestCase(0, TestName = "Component_invalid_max_items(0)")]
    [TestCase(-1, TestName = "Component_invalid_max_items(-1)")]
    public void Component_invalid_max_items(int maxItems)
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(fields: $$""" "nav": { "type": "list", "maxItems": {{maxItems}}, "item": { {{NavItem}} } } """));
        AssertProblems(theme, ("components/hero/hero.schema.json", ProblemCodes.ComponentInvalidMaxItems));
    }

    [TestCase(""" "label": { "type": "string" } """, ProblemCodes.ComponentInvalidFieldType, TestName = "Item_fields_are_checked(invalid type)")]
    [TestCase(""" "label": { "default": "x" } """, ProblemCodes.ComponentInvalidFieldType, TestName = "Item_fields_are_checked(missing type)")]
    [TestCase(""" "style": { "type": "choice" } """, ProblemCodes.ComponentMissingOptions, TestName = "Item_fields_are_checked(choice without options)")]
    public void Item_fields_are_checked(string item, string code)
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(fields: $$""" "nav": { "type": "list", "item": { {{item}} } } """));
        var problems = ThemeValidator.Validate(ThemeLoader.Load(theme.Root));
        Assert.That(problems.Select(p => (p.Path, p.Code)), Is.EqualTo(new[] { ("components/hero/hero.schema.json", code) }));
        Assert.That(problems[0].Message, Does.StartWith("Field \"nav."), "the message names the item field as list.field");
    }

    [Test]
    public void A_list_with_a_missing_item_and_a_bad_max_items_reports_both()
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(fields: """ "nav": { "type": "list", "maxItems": 0 } """));
        AssertProblems(theme,
            ("components/hero/hero.schema.json", ProblemCodes.ComponentInvalidMaxItems),
            ("components/hero/hero.schema.json", ProblemCodes.ComponentMissingItem));
    }

    [Test]
    public void A_wrongly_typed_item_or_max_items_is_invalid_json()
    {
        using var theme = ValidTheme().With("components/hero/hero.schema.json", HeroSchema(fields: """ "nav": { "type": "list", "maxItems": "8", "item": { } } """));
        Assert.That(Problems(theme).Select(p => p.Code), Is.EqualTo(new[] { ProblemCodes.ThemeInvalidJson }));
        Assert.That(ThemeValidator.Validate(ThemeLoader.Load(theme.Root)).Single().Message, Is.EqualTo("$.fields.nav.maxItems must be a number, found text (\"8\")."));
    }

    // layout.*

    [TestCase(""" { "mode": "list" } """, TestName = "Layout_invalid_front_matter(missing source)")]
    [TestCase(""" { "source": "inventory" } """, TestName = "Layout_invalid_front_matter(missing mode)")]
    [TestCase(""" { "source": "inventory", "mode": "grid" } """, TestName = "Layout_invalid_front_matter(unknown mode)")]
    [TestCase(""" { "source": "inventory", "mode": "record" } """, TestName = "Layout_invalid_front_matter(record without key)")]
    [TestCase(""" { "source": "inventory", "mode": "list", "pageSize": 0 } """, TestName = "Layout_invalid_front_matter(pageSize 0)")]
    public void Layout_invalid_front_matter(string data)
    {
        using var theme = ValidTheme().With("layouts/inventory.liquid", FrontMatter(data));
        AssertProblems(theme, ("layouts/inventory.liquid", ProblemCodes.LayoutInvalidFrontMatter));
    }

    // layout.unknown_section and template.* are found by compiling: see ThemeRendererTests.
}
