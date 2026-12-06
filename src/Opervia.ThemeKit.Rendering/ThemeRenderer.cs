using System.Text;
using System.Text.Json.Nodes;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering;

/// <summary>Result of <see cref="ThemeRenderer.Compile"/>. <see cref="Renderer"/> is null when there are problems.</summary>
public sealed record RendererCompileResult(ThemeRenderer? Renderer, IReadOnlyList<Problem> Problems);

/// <summary>
/// Renders one theme's layouts against an already-resolved site (AGENTS.md §5.6). Knows the theme format, not the
/// template engine: templates are compiled, analyzed and rendered through <see cref="ITemplateEngine"/>.
/// Compile once per theme; <see cref="RenderAsync"/> is safe to call concurrently.
/// </summary>
public sealed class ThemeRenderer
{
    /// <summary>The filter that makes a URL safe (<see cref="UrlRules"/>); every engine must provide it.</summary>
    public const string SafeUrlFilter = "safe_url";

    /// <summary>The filter that turns an asset path into <c>/assets/…</c>; every engine must provide it.</summary>
    public const string AssetUrlFilter = "asset_url";

    /// <summary>The filter that puts the site's URL before a path; every engine must provide it.</summary>
    public const string AbsoluteUrlFilter = "absolute_url";

    /// <summary>Filters whose output can't choose a URL's scheme, so it may start an <c>href</c> or <c>src</c> value.</summary>
    private static readonly HashSet<string> UrlSafeFilters = new(StringComparer.Ordinal) { SafeUrlFilter, AssetUrlFilter, AbsoluteUrlFilter };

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
    }

    /// <summary>
    /// Compiles every layout, component and snippet, then checks what they use. Errors: <c>template.parse_error</c>,
    /// <c>template.too_large</c> and <c>layout.unknown_section</c>. Warnings: <c>template.unsafe_url</c> and
    /// <c>template.data_in_style</c>. <see cref="RendererCompileResult.Renderer"/> is null only when there are errors.
    /// Run after <see cref="ThemeValidator"/>: a full validation is load + validate + compile.
    /// </summary>
    public static RendererCompileResult Compile(Theme theme, ITemplateEngine? engine = null)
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

        foreach (var (name, component) in compiled.Components)
        {
            compiled.Partials[$"components/{name}"] = component;
        }

        foreach (var template in compiled.Layouts.Values.Concat(compiled.Components.Values).Concat(compiled.Partials.Values).Distinct())
        {
            var analysis = engine.Analyze(template);
            foreach (var section in analysis.Sections)
            {
                if (!theme.Components.ContainsKey(section.Name))
                {
                    problems.Add(new Problem(At(template, section.Line), ProblemCodes.LayoutUnknownSection, $"{{% section \"{section.Name}\" %}}: there is no component \"{section.Name}\"."));
                }
            }

            foreach (var output in analysis.PlacedOutputs)
            {
                if (output.Placement == OutputPlacement.UrlAttributeStart && !IsUrlSafe(output))
                {
                    problems.Add(new Problem(At(template, output.Line), ProblemCodes.TemplateUnsafeUrl, $"{output.Attribute}=\"{{{{ {output.Variable ?? "…"} }}}}\" lets data choose the URL's scheme, e.g. javascript:. End the output with | safe_url.", ProblemSeverity.Warning));
                }
                else if (output.Placement is OutputPlacement.StyleAttribute or OutputPlacement.StyleElement)
                {
                    var where = output.Placement == OutputPlacement.StyleAttribute ? "a style=\"…\" attribute" : "a <style> element";
                    problems.Add(new Problem(At(template, output.Line), ProblemCodes.TemplateDataInStyle, $"{{{{ {output.Variable ?? "…"} }}}} writes data into {where}. Values reach CSS only through theme tokens and {{% theme_styles %}}.", ProblemSeverity.Warning));
                }
            }
        }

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

        var request = new TemplateRenderRequest(template, model, partials, name => Section(name, site), styles, siteUrl);
        return await engine.RenderAsync(request, cancellationToken);
    }

    private SectionContent? Section(string name, ResolvedSite site)
    {
        if (!components.TryGetValue(name, out var template) || !site.Sections.TryGetValue(name, out var section))
        {
            return null;
        }

        var fields = new JsonObject();
        foreach (var (fieldName, value) in section.Fields)
        {
            fields[fieldName] = value?.DeepClone();
        }

        return new SectionContent(template, section.Variant, fields);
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

        var match = collection.OfType<JsonObject>().FirstOrDefault(record => record[declared.Key ?? ""] is JsonValue value && value.ToString() == recordKey)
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
        var css = new StringBuilder("<style>:root{");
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

            css.Append("--").Append(name.Replace('.', '-')).Append(':').Append(value).Append(';');
        }

        css.Append("}</style>");
        if (theme.Assets.Contains("theme.css"))
        {
            css.Append("\n<link rel=\"stylesheet\" href=\"/assets/theme.css\">");
        }

        return css.ToString();
    }

    private sealed class Compiled
    {
        public Dictionary<string, ICompiledTemplate> Layouts { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, ICompiledTemplate> Components { get; } = new(StringComparer.Ordinal);

        /// <summary>What <c>{% render %}</c> may use: snippets by name, components as <c>components/name</c>.</summary>
        public Dictionary<string, ICompiledTemplate> Partials { get; } = new(StringComparer.Ordinal);
    }
}
