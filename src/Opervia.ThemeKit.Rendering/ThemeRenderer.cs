using System.Text;
using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering;

/// <summary>Result of <see cref="ThemeRenderer.Compile"/>. <see cref="Renderer"/> is null when there are problems.</summary>
internal sealed record RendererCompileResult(ThemeRenderer? Renderer, IReadOnlyList<Problem> Problems);

/// <summary>
/// Renders one theme's layouts against an already-resolved site (AGENTS.md §5.6). Knows the theme format, not the
/// template engine: templates are compiled, analyzed and rendered through <see cref="ITemplateEngine"/>.
/// Compile once per theme; <see cref="RenderAsync"/> is safe to call concurrently.
/// </summary>
public sealed class ThemeRenderer
{
    /// <summary>The filter that makes a URL safe (<see cref="UrlRules"/>); every engine must provide it.</summary>
    internal const string SafeUrlFilter = "safe_url";

    /// <summary>The filter that turns an asset path into <c>/assets/…</c>; every engine must provide it.</summary>
    internal const string AssetUrlFilter = "asset_url";

    /// <summary>The filter that puts the site's URL before a path; every engine must provide it.</summary>
    internal const string AbsoluteUrlFilter = "absolute_url";

    /// <summary>The filter that renders a value with the Markdown subset; every engine must provide it.</summary>
    internal const string MarkdownFilter = "markdown";

    /// <summary>Filters whose output can't choose a URL's scheme, so it may start an <c>href</c> or <c>src</c> value.</summary>
    private static readonly HashSet<string> UrlSafeFilters = new(StringComparer.Ordinal) { SafeUrlFilter, AssetUrlFilter, AbsoluteUrlFilter };

    /// <summary><c>{% render "components/…" %}</c> is refused (open question 12): components are placed with <c>{% section %}</c>.</summary>
    private const string ComponentRenderPrefix = "components/";

    private readonly Theme theme;
    private readonly ITemplateEngine engine;
    private readonly IReadOnlyDictionary<string, ICompiledTemplate> layouts;
    private readonly IReadOnlyDictionary<string, ICompiledTemplate> components;
    private readonly IReadOnlyDictionary<string, ICompiledTemplate> partials;

    private ThemeRenderer(Theme theme, ITemplateEngine engine, Compiled compiled)
    {
        this.theme = theme;
        this.engine = engine;
        layouts = compiled.Layouts;
        components = compiled.Components;
        partials = compiled.Partials;
        SectionIds = compiled.SectionIds;
    }

    /// <summary>
    /// Compiles every layout, component and snippet, then checks what they use. Errors: <c>template.parse_error</c>,
    /// <c>template.too_large</c>, <c>layout.unknown_section</c>, <c>layout.invalid_section_id</c>,
    /// <c>layout.reserved_section_argument</c>, <c>template.component_render</c>, <c>template.unquoted_attribute</c>, and <c>defaults.unknown_section</c> / <c>defaults.unknown_variant</c>
    /// for <c>defaults</c> keys that aren't component names (section ids). Warnings: <c>template.unsafe_url</c>,
    /// <c>template.data_in_style</c>, <c>template.undeclared_field</c>, <c>template.unknown_filter</c>, and <c>defaults.unknown_field</c> for those section-id keys. <see cref="RendererCompileResult.Renderer"/> is null only when there are errors.
    /// Run after <see cref="ThemeValidator"/>: a full validation is load + validate + compile.
    /// </summary>
    internal static RendererCompileResult Compile(Theme theme, ITemplateEngine? engine = null)
    {
        engine ??= TemplateEngine.Default;
        var problems = new List<Problem>();
        var compiled = new Compiled();

        foreach (var layout in theme.Layouts.Values)
        {
            Add(compiled.Layouts, layout.Name, new TemplateSource(layout.Path, layout.Body, layout.BodyStartLine));
        }

        foreach (var component in theme.Components.Values)
        {
            if (component is { Template: { } source, TemplatePath: { } path })
            {
                Add(compiled.Components, component.Name, new TemplateSource(path, source));
            }
        }

        foreach (var (name, source) in theme.Snippets)
        {
            Add(compiled.Partials, name, new TemplateSource($"snippets/{name}.liquid", source));
        }

        var analyses = new Dictionary<ICompiledTemplate, TemplateAnalysis>(ReferenceEqualityComparer.Instance);
        foreach (var template in compiled.Layouts.Values.Concat(compiled.Components.Values).Concat(compiled.Partials.Values).Distinct())
        {
            var analysis = analyses[template] = engine.Analyze(template);
            foreach (var section in analysis.Sections)
            {
                CheckSection(theme, At(template, section.Line), section, compiled.SectionIds, problems);
            }

            foreach (var output in analysis.PlacedOutputs)
            {
                if (output.Placement == OutputPlacement.UnquotedAttribute)
                {
                    var written = $"{{{{ {output.Variable ?? "…"} }}}}";
                    problems.Add(new Problem(At(template, output.Line), ProblemCodes.TemplateUnquotedAttribute, $"{written} is written into the unquoted value of the {output.Attribute} attribute, where a space in the data starts a new attribute (e.g. onmouseover=…). Quote the value: {output.Attribute}=\"{written}\"."));
                }
                else if (output.Placement == OutputPlacement.UrlAttributeStart && !IsUrlSafe(output))
                {
                    problems.Add(new Problem(At(template, output.Line), ProblemCodes.TemplateUnsafeUrl, $"{output.Attribute}=\"{{{{ {output.Variable ?? "…"} }}}}\" lets data choose the URL's scheme, e.g. javascript:. End the output with | safe_url.", ProblemSeverity.Warning));
                }
                else if (output.Placement is OutputPlacement.StyleAttribute or OutputPlacement.StyleElement)
                {
                    var where = output.Placement == OutputPlacement.StyleAttribute ? "a style=\"…\" attribute" : "a <style> element";
                    problems.Add(new Problem(At(template, output.Line), ProblemCodes.TemplateDataInStyle, $"{{{{ {output.Variable ?? "…"} }}}} writes data into {where}. Values reach CSS only through theme tokens and {{% theme_styles %}}.", ProblemSeverity.Warning));
                }
            }

            foreach (var snippet in analysis.Snippets.Where(s => s.Name.StartsWith(ComponentRenderPrefix, StringComparison.Ordinal)))
            {
                var component = snippet.Name[ComponentRenderPrefix.Length..];
                problems.Add(new Problem(At(template, snippet.Line), ProblemCodes.TemplateComponentRender, $"{{% render \"{snippet.Name}\" %}} renders a component as a snippet, which isn't supported: place it with {{% section \"{component}\" %}}, which gives it its variant and fields."));
            }

            foreach (var filter in analysis.UnknownFilters)
            {
                var hint = filter.Suggestion is { } close ? $" Did you mean \"{close}\"?" : "";
                problems.Add(new Problem(At(template, filter.Line), ProblemCodes.TemplateUnknownFilter, $"\"{filter.Name}\" isn't a filter, so it does nothing: the value is written unchanged.{hint}", ProblemSeverity.Warning));
            }
        }

        CheckDefaultsKeys(theme, compiled.SectionIds, problems);
        problems.AddRange(UndeclaredFields.Find(theme, compiled.Layouts, compiled.Components, compiled.Partials, analyses));

        return problems.Any(p => p.IsError)
            ? new RendererCompileResult(null, problems)
            : new RendererCompileResult(new ThemeRenderer(theme, engine, compiled), problems);

        static string At(ICompiledTemplate template, int? line) => line is { } l ? $"{template.Path}:{l}" : template.Path;

        // The output's own last filter decides; with no filters, a variable every assign of which ended with a safe filter.
        static bool IsUrlSafe(PlacedOutput output) => output.Filters is [.., var last]
            ? UrlSafeFilters.Contains(last)
            : output.AssignFilters is { Count: > 0 } assigned && assigned.All(UrlSafeFilters.Contains);

        void Add(Dictionary<string, ICompiledTemplate> into, string name, TemplateSource source)
        {
            var result = engine.Compile(source);
            problems.AddRange(result.Problems);
            if (result.Template is { } template)
            {
                into[name] = template;
            }
        }
    }

    /// <summary>
    /// <c>layout.unknown_section</c>, <c>layout.reserved_section_argument</c> and <c>layout.invalid_section_id</c> for
    /// one <c>{% section %}</c> tag; a valid id is added to <paramref name="sectionIds"/>.
    /// </summary>
    private static void CheckSection(Theme theme, string at, SectionReference section, Dictionary<string, string> sectionIds, List<Problem> problems)
    {
        var tag = $"{{% section \"{section.Name ?? "…"}\" %}}";
        if (section.Name is { } unknown && !theme.Components.ContainsKey(unknown))
        {
            problems.Add(new Problem(at, ProblemCodes.LayoutUnknownSection, $"{tag}: there is no component \"{unknown}\"."));
        }

        foreach (var argument in section.Arguments.Where(a => a != SectionPlacement.IdArgument && SectionPlacement.ReservedArguments.Contains(a)).Distinct())
        {
            problems.Add(new Problem(at, ProblemCodes.LayoutReservedSectionArgument, $"{tag}: \"{argument}\" is a reserved name and can't be passed to a section (reserved: {string.Join(", ", SectionPlacement.ReservedArguments)}). Choose another name."));
        }

        if (!section.Arguments.Contains(SectionPlacement.IdArgument))
        {
            return;
        }

        string? error = null;
        if (section.Id is not { } id)
        {
            error = "the id must be a quoted string, e.g. id: \"home-latest\".";
        }
        else if (section.Name is not { } name)
        {
            error = $"a section with id \"{id}\" needs its component name written as a quoted string.";
        }
        else if (!SectionPlacement.IsValidId(id))
        {
            error = $"id \"{id}\" must be lowercase letters and digits joined by hyphens, e.g. home-latest.";
        }
        else if (theme.Components.ContainsKey(id))
        {
            error = $"id \"{id}\" is the name of a component; choose another id.";
        }
        else if (!theme.Components.ContainsKey(name))
        {
            return; // Already reported as layout.unknown_section.
        }
        else if (sectionIds.TryGetValue(id, out var other) && other != name)
        {
            error = $"id \"{id}\" already places component \"{other}\"; an id places one component.";
        }
        else
        {
            sectionIds[id] = name;
        }

        if (error is not null)
        {
            problems.Add(new Problem(at, ProblemCodes.LayoutInvalidSectionId, $"{tag}: {error}"));
        }
    }

    /// <summary>
    /// <c>defaults</c> keys that aren't component names must be section ids found in a template. Checked here, not in
    /// <see cref="ThemeValidator"/>, because only compiling finds the ids. Component keys are checked by the validator.
    /// </summary>
    private static void CheckDefaultsKeys(Theme theme, Dictionary<string, string> sectionIds, List<Problem> problems)
    {
        foreach (var (key, values) in theme.Manifest.Defaults)
        {
            if (theme.Components.ContainsKey(key))
            {
                continue;
            }

            if (!sectionIds.TryGetValue(key, out var component))
            {
                problems.Add(new Problem(ThemeLoader.ManifestFileName, ProblemCodes.DefaultsUnknownSection, $"defaults.{key}: there is no component or section id \"{key}\"."));
                continue;
            }

            if (theme.Components[component].Schema is not { } schema)
            {
                continue;
            }

            if (values.Variant is { } variant && !schema.Variants.Contains(variant))
            {
                problems.Add(new Problem(ThemeLoader.ManifestFileName, ProblemCodes.DefaultsUnknownVariant, $"defaults.{key}: section id \"{key}\" places component \"{component}\", which has no variant \"{variant}\"."));
            }

            foreach (var unknown in UnknownField.Find(schema, values.Fields))
            {
                problems.Add(new Problem(ThemeLoader.ManifestFileName, ProblemCodes.DefaultsUnknownField, unknown.Message($"defaults.{key}", component), ProblemSeverity.Warning));
            }
        }
    }

    /// <summary>
    /// Every section id the theme's templates use, with the component it places, e.g. <c>home-latest</c> → <c>vehicle-grid</c>.
    /// Pass it to <see cref="SiteResolver.Resolve"/> so a site's <c>sections</c> and the theme's <c>defaults</c> can use ids.
    /// </summary>
    public IReadOnlyDictionary<string, string> SectionIds { get; }

    /// <summary>Renders a layout to HTML, or returns the problem that stopped it (path: the layout).</summary>
    /// <param name="data">The data file, e.g. <c>{ "inventory": [ … ] }</c>; untrusted. Needed when the layout declares <c>data</c>.</param>
    /// <param name="recordKey">For <c>record</c> layouts: the value of the layout's <c>data.key</c> property to look up.</param>
    /// <exception cref="RenderNotFoundException">The layout, or the record, does not exist.</exception>
    public async Task<RenderResult> RenderAsync(string layoutName, ResolvedSite site, JsonObject? data = null, string? recordKey = null, CancellationToken cancellationToken = default)
    {
        if (!layouts.TryGetValue(layoutName, out var template))
        {
            throw new RenderNotFoundException($"The theme has no layout \"{layoutName}\".");
        }

        var layout = theme.Layouts[layoutName];
        string? siteUrl = null;
        if (site.Url is { } url && !UrlRules.TryGetOrigin(url, out siteUrl))
        {
            // Re-checked here like token values, because the host supplies it.
            return RenderResult.Failure(new Problem(layout.Path, ProblemCodes.RenderError, $"The site URL \"{url}\" is not an http or https origin such as https://www.example.com (no path, query or fragment)."));
        }

        var model = BuildModel(layout, site, siteUrl, data, recordKey, out var modelError);
        var styles = BuildStyles(site, out var stylesError);
        if ((modelError ?? stylesError) is { } error)
        {
            return RenderResult.Failure(new Problem(layout.Path, ProblemCodes.RenderError, error));
        }

        var request = new TemplateRenderRequest(template, model, partials, (name, id) => Section(name, id, site), styles, siteUrl);
        return await engine.RenderAsync(request, cancellationToken);
    }

    /// <summary>A section's values: those resolved for its id when the site has them, otherwise those for its component.</summary>
    private SectionContent? Section(string name, string? id, ResolvedSite site)
    {
        if (!components.TryGetValue(name, out var template))
        {
            return null;
        }

        if (!(id is not null && site.Sections.TryGetValue(id, out var section)) && !site.Sections.TryGetValue(name, out section))
        {
            return null;
        }

        var schema = theme.Components.TryGetValue(name, out var component) ? component.Schema?.Fields : null;
        return new SectionContent(template, section.Variant, CopyFields(section.Fields, schema));
    }

    /// <summary>
    /// A fresh copy of resolved field values, with each <c>richtext</c> string, in list items too, replaced by its
    /// Markdown subset HTML (<see cref="HtmlFragment"/>). Other values, and richtext values that aren't strings, are copied as they are.
    /// </summary>
    private static JsonObject CopyFields(IEnumerable<KeyValuePair<string, JsonNode?>> values, IReadOnlyDictionary<string, FieldDefinition>? schema)
    {
        var fields = new JsonObject();
        foreach (var (fieldName, value) in values)
        {
            FieldDefinition? definition = null;
            schema?.TryGetValue(fieldName, out definition);
            fields[fieldName] = (definition?.Type, value) switch
            {
                ("richtext", JsonValue text) when text.TryGetValue<string>(out var markdown) => HtmlFragment.NodeFromMarkdown(markdown),
                ("list", JsonArray items) when definition!.Item is { } item =>
                    new JsonArray(items.Select(entry => entry is JsonObject itemValues ? CopyFields(itemValues, item) : entry?.DeepClone()).ToArray()),
                _ => value?.DeepClone(),
            };
        }

        return fields;
    }

    /// <summary>The dedicated model (AGENTS.md §6.5): only JSON nodes, copied so renders never share or mutate input.</summary>
    private static JsonObject BuildModel(Layout layout, ResolvedSite site, string? siteUrl, JsonObject? data, string? recordKey, out string? error)
    {
        error = null;
        var tokens = new JsonObject();
        foreach (var (name, value) in site.Tokens)
        {
            tokens[name] = value;
        }

        var brand = new JsonObject();
        foreach (var (name, value) in site.Brand)
        {
            brand[name] = value?.DeepClone();
        }

        var siteObject = new JsonObject { ["tokens"] = tokens, ["brand"] = brand };
        if (siteUrl is not null)
        {
            siteObject["url"] = siteUrl;
        }

        var model = new JsonObject { ["site"] = siteObject };

        if (layout.FrontMatter.Data is not { Source: { } source, Mode: { } mode } declared)
        {
            return model;
        }

        if (data?[source] is not JsonArray collection)
        {
            error = $"Layout \"{layout.Name}\" needs a \"{source}\" list in the data.";
            return model;
        }

        if (mode == "list")
        {
            var take = Math.Min(declared.PageSize ?? int.MaxValue, collection.Count);
            model["records"] = new JsonArray(collection.Take(take).Select(record => record?.DeepClone()).ToArray());
            return model;
        }

        if (recordKey is null)
        {
            error = $"Layout \"{layout.Name}\" shows one record and needs a record key (its \"{declared.Key}\" value).";
            return model;
        }

        var match = collection.OfType<JsonObject>().FirstOrDefault(record => RecordKey.Matches(record[declared.Key ?? ""], recordKey))
            ?? throw new RenderNotFoundException($"No \"{source}\" record has {declared.Key} \"{recordKey}\".");
        model["record"] = match.DeepClone();
        return model;
    }

    /// <summary>
    /// <c>&lt;style&gt;:root{--token: value;…}&lt;/style&gt;</c>, then a link to <c>assets/theme.css</c> if the theme has one.
    /// Every name and value is re-checked here (AGENTS.md §6.6), because a host may supply its own <see cref="ResolvedSite"/>.
    /// </summary>
    private string BuildStyles(ResolvedSite site, out string? error)
    {
        error = null;
        var faces = new List<string>();
        var properties = new StringBuilder();
        foreach (var (name, token) in theme.Manifest.Tokens)
        {
            if (!site.Tokens.TryGetValue(name, out var value))
            {
                continue;
            }

            if (!TokenValues.IsValidName(name) || token.Type is not { } type || !TokenValues.IsWellFormed(type, value) || !TokenValues.IsInOptions(token, value))
            {
                error = $"Token \"{name}\" has a value that is not a valid {token.Type}; it was not written into CSS.";
                return "";
            }

            if (type == "font")
            {
                var option = TokenValues.FindOption(token, value);
                var fallback = option?.Fallback ?? TokenValues.DefaultFontFallback;
                if (!TokenValues.FontFallbacks.Contains(fallback) || !AddFontFaces(value, option, faces))
                {
                    error = $"Token \"{name}\": option \"{value}\" has an invalid fallback or font file; it was not written into CSS.";
                    return "";
                }

                value = $"\"{value}\",{fallback}";
            }

            properties.Append("--").Append(name.Replace('.', '-')).Append(':').Append(value).Append(';');
        }

        var css = new StringBuilder("<style>");
        foreach (var face in faces)
        {
            css.Append(face).Append('\n');
        }

        css.Append(":root{").Append(properties).Append("}</style>");
        if (theme.Assets.Contains("theme.css"))
        {
            css.Append("\n<link rel=\"stylesheet\" href=\"/assets/theme.css\">");
        }

        return css.ToString();
    }

    /// <summary>
    /// One <c>@font-face</c> rule per file of the chosen option, skipping rules already written for another token.
    /// False when a file isn't a valid font file of this theme (checked again, like token values).
    /// </summary>
    private bool AddFontFaces(string family, TokenOption? option, List<string> faces)
    {
        foreach (var file in option?.Files ?? [])
        {
            if (file.Path is not { } path || !TokenValues.IsFontFile(path, theme.Assets)
                || file.Weight is < 1 or > 1000 || (file.Style is { } s && !TokenValues.FontStyles.Contains(s)))
            {
                return false;
            }

            var url = "/assets/" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
            var face = $"@font-face{{font-family:\"{family}\";src:url(\"{url}\") format(\"woff2\");font-weight:{file.Weight ?? 400};font-style:{file.Style ?? "normal"};font-display:swap}}";
            if (!faces.Contains(face))
            {
                faces.Add(face);
            }
        }

        return true;
    }

    private sealed class Compiled
    {
        public Dictionary<string, ICompiledTemplate> Layouts { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, ICompiledTemplate> Components { get; } = new(StringComparer.Ordinal);

        /// <summary>What <c>{% render %}</c> may use: the theme's snippets, by name. Components are placed only with <c>{% section %}</c>.</summary>
        public Dictionary<string, ICompiledTemplate> Partials { get; } = new(StringComparer.Ordinal);

        /// <summary>Section id → the component it places.</summary>
        public Dictionary<string, string> SectionIds { get; } = new(StringComparer.Ordinal);
    }
}
