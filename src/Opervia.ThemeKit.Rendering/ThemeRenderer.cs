using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Fluid;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering;

/// <summary>Result of <see cref="ThemeRenderer.Compile"/>. <see cref="Renderer"/> is null when any template failed.</summary>
public sealed record RendererCompileResult(ThemeRenderer? Renderer, IReadOnlyList<Problem> Problems);

/// <summary>
/// Renders one theme's layouts against an already-resolved site (AGENTS.md §5.6) inside the §6 sandbox.
/// Compile once per theme; <see cref="RenderAsync"/> is safe to call concurrently.
/// </summary>
public sealed partial class ThemeRenderer
{
    /// <summary>Shared and thread-safe (Fluid docs); the custom tags read their per-render state from the context.</summary>
    private static readonly FluidParser Parser = CreateParser();

    private readonly Theme theme;
    private readonly RenderLimits limits;
    private readonly IReadOnlyDictionary<string, IFluidTemplate> layouts;
    private readonly IReadOnlyDictionary<string, IFluidTemplate> components;
    private readonly TemplateOptions options;

    private ThemeRenderer(Theme theme, RenderLimits limits, Dictionary<string, IFluidTemplate> layouts, Dictionary<string, IFluidTemplate> components)
    {
        this.theme = theme;
        this.limits = limits;
        this.layouts = layouts;
        this.components = components;
        options = new TemplateOptionsBuilder()
            .WithMaxRecursion(limits.MaxRecursion)
            .WithMaxSteps(limits.MaxSteps)
            .WithMaxOutputSize(limits.MaxOutputSize)
            .WithMaxCollectionSize(limits.MaxCollectionSize)
            .WithFileProvider(new InMemoryTemplateProvider(theme))
            .ConfigureFilters(ThemeFilters.Register)
            .Build();
    }

    /// <summary>
    /// Parses every layout, component and snippet. Problems: <c>template.parse_error</c> (with the line in the file)
    /// and <c>template.too_large</c>.
    /// </summary>
    public static RendererCompileResult Compile(Theme theme, RenderLimits? limits = null)
    {
        limits ??= RenderLimits.Default;
        var problems = new List<Problem>();

        var layouts = new Dictionary<string, IFluidTemplate>(StringComparer.Ordinal);
        foreach (var layout in theme.Layouts.Values)
        {
            if (TryParse(layout.Body, layout.Path, layout.BodyStartLine, limits, problems) is { } template)
            {
                layouts[layout.Name] = template;
            }
        }

        var components = new Dictionary<string, IFluidTemplate>(StringComparer.Ordinal);
        foreach (var component in theme.Components.Values)
        {
            if (component is { Template: { } source, TemplatePath: { } path } && TryParse(source, path, 1, limits, problems) is { } template)
            {
                components[component.Name] = template;
            }
        }

        // Snippets are served to {% render %} as source, but parsed here so their errors surface before any render.
        foreach (var (name, source) in theme.Snippets)
        {
            TryParse(source, $"snippets/{name}.liquid", 1, limits, problems);
        }

        return problems.Count > 0
            ? new RendererCompileResult(null, problems)
            : new RendererCompileResult(new ThemeRenderer(theme, limits, layouts, components), problems);
    }

    /// <summary>Renders a layout to HTML.</summary>
    /// <param name="data">The data file, e.g. <c>{ "inventory": [ … ] }</c>; untrusted. Needed when the layout declares <c>data</c>.</param>
    /// <param name="recordKey">For <c>record</c> layouts: the value of the layout's <c>data.key</c> property to look up.</param>
    /// <exception cref="RenderNotFoundException">The layout, or the record, does not exist.</exception>
    /// <exception cref="RenderException">A sandbox limit was hit, the data doesn't fit the layout, or a token value is invalid.</exception>
    public async Task<string> RenderAsync(string layoutName, ResolvedSite site, JsonObject? data = null, string? recordKey = null, CancellationToken cancellationToken = default)
    {
        if (!layouts.TryGetValue(layoutName, out var template))
        {
            throw new RenderNotFoundException($"The theme has no layout \"{layoutName}\".");
        }

        var layout = theme.Layouts[layoutName];
        var model = BuildModel(layout, site, data, recordKey);
        var state = new RenderState(components, site, BuildStyles(site));

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (limits.Timeout > TimeSpan.Zero)
        {
            deadline.CancelAfter(limits.Timeout);
        }
        else
        {
            await deadline.CancelAsync();
        }

        var context = new TemplateContext(model, options) { CancellationToken = deadline.Token };
        context.AmbientValues[ThemeTags.StateKey] = state;

        try
        {
            return await template.RenderAsync(context, HtmlEncoder.Default, isolateContext: true);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new RenderException($"Rendering layout \"{layoutName}\" took longer than {limits.Timeout.TotalSeconds:0.###} s and was stopped.");
        }
        catch (FileNotFoundException ex)
        {
            throw new RenderException($"Rendering layout \"{layoutName}\" stopped: {{% render \"{ex.Message}\" %}} is not a snippet in this theme.", ex);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FluidException)
        {
            throw new RenderException($"Rendering layout \"{layoutName}\" stopped: {ex.Message}", ex);
        }
    }

    /// <summary>The dedicated model (AGENTS.md §6.5): only JSON nodes, copied so renders never share or mutate input.</summary>
    private static JsonObject BuildModel(Layout layout, ResolvedSite site, JsonObject? data, string? recordKey)
    {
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

        var model = new JsonObject { ["site"] = new JsonObject { ["tokens"] = tokens, ["brand"] = brand } };

        if (layout.FrontMatter.Data is not { Source: { } source, Mode: { } mode } declared)
        {
            return model;
        }

        if (data?[source] is not JsonArray collection)
        {
            throw new RenderException($"Layout \"{layout.Name}\" needs a \"{source}\" list in the data.");
        }

        if (mode == "list")
        {
            var take = Math.Min(declared.PageSize ?? int.MaxValue, collection.Count);
            model["records"] = new JsonArray(collection.Take(take).Select(record => record?.DeepClone()).ToArray());
            return model;
        }

        if (recordKey is null)
        {
            throw new RenderException($"Layout \"{layout.Name}\" shows one record and needs a record key (its \"{declared.Key}\" value).");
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
    private string BuildStyles(ResolvedSite site)
    {
        var css = new StringBuilder("<style>:root{");
        foreach (var (name, token) in theme.Manifest.Tokens)
        {
            if (!site.Tokens.TryGetValue(name, out var value))
            {
                continue;
            }

            if (!TokenValues.IsValidName(name) || token.Type is not { } type || !TokenValues.IsWellFormed(type, value) || !TokenValues.IsInOptions(token, value))
            {
                throw new RenderException($"Token \"{name}\" has a value that is not a valid {token.Type}; it was not written into CSS.");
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

    private static IFluidTemplate? TryParse(string source, string path, int firstLine, RenderLimits limits, List<Problem> problems)
    {
        var bytes = Encoding.UTF8.GetByteCount(source);
        if (bytes > limits.MaxTemplateBytes)
        {
            problems.Add(new Problem(path, ProblemCodes.TemplateTooLarge, $"Template is {bytes / 1024} KB; the limit is {limits.MaxTemplateBytes / 1024} KB."));
            return null;
        }

        try
        {
            return Parser.Parse(source);
        }
        catch (ParseException ex)
        {
            var located = ex.Position is { } position ? $"{path}:{position.Line + firstLine - 1}" : path;
            var column = ex.Position is { } p ? $" (column {p.Column})" : "";
            var firstLineOfMessage = ex.Message.Split('\n', 2)[0].TrimEnd();
            problems.Add(new Problem(located, ProblemCodes.TemplateParseError, PositionSuffix().Replace(firstLineOfMessage, "") + column));
            return null;
        }
    }

    private static FluidParser CreateParser()
    {
        var parser = new FluidParser();
        ThemeTags.Register(parser);
        return parser;
    }

    /// <summary>Fluid's first message line ends with " at (line:column)"; the problem's path and message carry that instead.</summary>
    [GeneratedRegex(@"\s+at \(\d+:\d+\)\s*$")]
    private static partial Regex PositionSuffix();

    /// <summary>
    /// Serves only this theme's snippets (<c>{% render "name" %}</c>) and component templates
    /// (<c>{% render "components/name" %}</c>) from memory (AGENTS.md §6.4). Nothing is read from disk,
    /// and any other name, including <c>../</c> paths, is not found.
    /// </summary>
    private sealed class InMemoryTemplateProvider : ITemplateFileProvider
    {
        private readonly Dictionary<string, string> sources = new(StringComparer.Ordinal);

        public InMemoryTemplateProvider(Theme theme)
        {
            foreach (var (name, source) in theme.Snippets)
            {
                sources[$"{name}.liquid"] = source;
            }

            foreach (var component in theme.Components.Values)
            {
                if (component.Template is { } source)
                {
                    sources[$"components/{component.Name}.liquid"] = source;
                }
            }
        }

        public ValueTask<TemplateSourceInfo> GetFileInfoAsync(string subpath, TemplateContext context, CancellationToken cancellationToken)
        {
            if (!sources.TryGetValue(subpath, out var source))
            {
                return ValueTask.FromResult<TemplateSourceInfo>(null!);
            }

            var bytes = Encoding.UTF8.GetBytes(source);
            return ValueTask.FromResult(new TemplateSourceInfo(
                DateTimeOffset.UnixEpoch,
                _ => ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false)),
                subpath));
        }
    }
}
