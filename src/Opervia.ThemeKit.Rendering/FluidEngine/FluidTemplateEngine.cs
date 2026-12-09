using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Fluid;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering.FluidEngine;

/// <summary>A template compiled by <see cref="FluidTemplateEngine"/>.</summary>
/// <param name="CacheKey">Unique per compiled template, so Fluid's partial cache never mixes two themes' snippets.</param>
internal sealed record FluidCompiledTemplate(string Path, string Source, int FirstLine, IFluidTemplate Parsed) : ICompiledTemplate
{
    public string CacheKey { get; } = Guid.NewGuid().ToString("N");
}

/// <summary>
/// <see cref="ITemplateEngine"/> on Fluid 3.0. The only code in the repository that uses Fluid types (AGENTS.md §2.8).
/// Options and the parser are built once and are thread-safe; a <see cref="TemplateContext"/> is created per render.
/// </summary>
internal sealed partial class FluidTemplateEngine : ITemplateEngine
{
    private const string RequestKey = "opervia.request";

    /// <summary>Shared and thread-safe. Statement locations give analysis its line numbers.</summary>
    private static readonly FluidParser Parser = CreateParser();

    private readonly RenderLimits limits;
    private readonly TemplateOptions options;

    public FluidTemplateEngine(RenderLimits limits)
    {
        this.limits = limits;
        options = new TemplateOptionsBuilder()
            .WithMaxRecursion(limits.MaxRecursion)
            .WithMaxSteps(limits.MaxSteps)
            .WithMaxOutputSize(limits.MaxOutputSize)
            .WithMaxCollectionSize(limits.MaxCollectionSize)
            .WithFileProvider(new DelegateTemplateFileProvider(GetPartialAsync))
            .AddValueConverter(value => FluidHtmlValue.Convert(value)!)
            .ConfigureFilters(FluidFilters.Register)
            .Build();
    }

    public TemplateCompileResult Compile(TemplateSource source)
    {
        var bytes = Encoding.UTF8.GetByteCount(source.Text);
        if (bytes > limits.MaxTemplateBytes)
        {
            return Failed(new Problem(source.Path, ProblemCodes.TemplateTooLarge, $"Template is {bytes / 1024} KB; the limit is {limits.MaxTemplateBytes / 1024} KB."));
        }

        try
        {
            return new TemplateCompileResult(new FluidCompiledTemplate(source.Path, source.Text, source.FirstLine, Parser.Parse(source.Text)), []);
        }
        catch (ParseException ex)
        {
            var path = ex.Position is { } position ? $"{source.Path}:{position.Line + source.FirstLine - 1}" : source.Path;
            var column = ex.Position is { } p ? $" (column {p.Column})" : "";
            var firstLineOfMessage = ex.Message.Split('\n', 2)[0].TrimEnd();
            return Failed(new Problem(path, ProblemCodes.TemplateParseError, PositionSuffix().Replace(firstLineOfMessage, "") + column));
        }

        static TemplateCompileResult Failed(Problem problem) => new(null, [problem]);
    }

    public TemplateAnalysis Analyze(ICompiledTemplate template) => FluidTemplateAnalyzer.Analyze(Unwrap(template), options.Filters);

    public async Task<RenderResult> RenderAsync(TemplateRenderRequest request, CancellationToken cancellationToken = default)
    {
        var template = Unwrap(request.Template);
        foreach (var partial in request.Partials.Values)
        {
            Unwrap(partial);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (limits.Timeout > TimeSpan.Zero)
        {
            deadline.CancelAfter(limits.Timeout);
        }
        else
        {
            await deadline.CancelAsync();
        }

        var context = new TemplateContext(request.Model, options) { CancellationToken = deadline.Token };
        context.AmbientValues[RequestKey] = request;

        try
        {
            return RenderResult.Success(await template.Parsed.RenderAsync(context, HtmlTextEncoder.Instance, isolateContext: true));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fail(ProblemCodes.RenderTimeout, $"The render took longer than {limits.Timeout.TotalSeconds:0.###} s and was stopped.");
        }
        catch (FileNotFoundException ex)
        {
            return Fail(ProblemCodes.RenderError, $"{{% render \"{ex.Message}\" %}}: there is no such snippet in this theme.");
        }
        catch (TemplateRenderFailure ex)
        {
            return Fail(ProblemCodes.RenderError, ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            // Fluid reports its limits as InvalidOperationException; the message is the only way to tell them apart.
            return ex.Message switch
            {
                var m when m.Contains("steps", StringComparison.Ordinal) => Fail(ProblemCodes.RenderMaxStepsExceeded, $"The render exceeded the limit of {limits.MaxSteps} steps."),
                var m when m.Contains("recursion", StringComparison.Ordinal) => Fail(ProblemCodes.RenderMaxRecursionExceeded, $"Templates were nested more than {limits.MaxRecursion} levels deep ({{% render %}} or {{% section %}})."),
                var m when m.Contains("output size", StringComparison.Ordinal) => Fail(ProblemCodes.RenderMaxOutputExceeded, $"The output exceeded {limits.MaxOutputSize} characters."),
                var m when m.Contains("collection size", StringComparison.Ordinal) => Fail(ProblemCodes.RenderMaxCollectionExceeded, $"A list exceeded {limits.MaxCollectionSize} items."),
                var m => Fail(ProblemCodes.RenderError, m),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Everything else: Fluid's LiquidException (comparing a string with a number, dividing by zero), FluidException,
            // and anything a tag or filter throws. No engine exception leaves this boundary (AGENTS.md §7).
            return Fail(ProblemCodes.RenderError, ex.Message);
        }

        RenderResult Fail(string code, string message) => RenderResult.Failure(new Problem(template.Path, code, message));
    }

    internal static TemplateRenderRequest CurrentRequest(TemplateContext context) =>
        (TemplateRenderRequest)context.AmbientValues[RequestKey];

    internal static FluidCompiledTemplate Unwrap(ICompiledTemplate template) =>
        template as FluidCompiledTemplate
            ?? throw new ArgumentException($"Template \"{template.Path}\" was not compiled by this engine.", nameof(template));

    /// <summary>
    /// <c>{% render %}</c> sees only <see cref="TemplateRenderRequest.Partials"/>, from memory (AGENTS.md §6.4):
    /// no disk paths, so <c>../</c> and absolute names are simply not found.
    /// </summary>
    private static ValueTask<TemplateSourceInfo> GetPartialAsync(string subpath, TemplateContext context, CancellationToken cancellationToken)
    {
        var name = subpath.EndsWith(".liquid", StringComparison.Ordinal) ? subpath[..^".liquid".Length] : subpath;
        if (!CurrentRequest(context).Partials.TryGetValue(name, out var partial))
        {
            return ValueTask.FromResult<TemplateSourceInfo>(null!);
        }

        var compiled = Unwrap(partial);
        var bytes = Encoding.UTF8.GetBytes(compiled.Source);
        return ValueTask.FromResult(new TemplateSourceInfo(
            DateTimeOffset.UnixEpoch,
            _ => ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false)),
            compiled.CacheKey));
    }

    private static FluidParser CreateParser()
    {
#pragma warning disable FLUID001 // Experimental in Fluid 3.0; used only for analysis line numbers (docs/decisions/0001).
        var parser = new ThemeFluidParser(new FluidParserOptions { TrackStatementLocations = true });
#pragma warning restore FLUID001
        FluidTags.Register(parser);
        return parser;
    }

    /// <summary>Fluid's first message line ends with " at (line:column)"; the problem's path and message carry that instead.</summary>
    [GeneratedRegex(@"\s+at \(\d+:\d+\)\s*$")]
    private static partial Regex PositionSuffix();
}
