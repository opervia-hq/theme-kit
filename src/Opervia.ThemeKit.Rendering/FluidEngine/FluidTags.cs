using System.Text.Encodings.Web;
using Fluid;
using Fluid.Ast;
using Fluid.Parser;
using Fluid.Values;
using Opervia.ThemeKit.Format;
using static Parlot.Fluent.Parsers;

namespace Opervia.ThemeKit.Rendering.FluidEngine;

/// <summary>
/// <c>{% section "name", id: "…", arg: value %}</c> and <c>{% theme_styles %}</c> (spec §5.5) on Fluid, and the value
/// <c>{% capture %}</c> stores (<see cref="FluidCapturedValue"/>).
/// </summary>
internal static class FluidTags
{
    public const string Section = "section";
    public const string ThemeStyles = "theme_styles";
    private const string Capture = "capture";

    public static void Register(ThemeFluidParser parser)
    {
        parser.RegisterParserTag(Section, parser.SectionTagSyntax, RenderSectionAsync);
        parser.RegisterEmptyTag(ThemeStyles, WriteThemeStyles);

        // Fluid's own capture still parses and runs; only the value it stores is replaced. The capture stays a child of
        // the wrapper, so template analysis still sees it.
        parser.RegisteredTags[Capture] = parser.RegisteredTags[Capture].Then<Statement>(statement => statement is CaptureStatement capture
            ? new ParserBlockStatement<CaptureStatement>(Capture, capture, [capture], CaptureAsync)
            : statement);

        // Removed (open question 34): include shares the caller's variables; every partial is isolated with render.
        parser.RegisteredTags[Include] = Always<Statement>(null!).Error(IncludeRemoved);
    }

    private const string Include = "include";

    /// <summary>The parse error <c>{% include %}</c> gives.</summary>
    public static readonly string IncludeRemoved = "{% include %} isn't supported: use {% render \"name\" %}, passing the variables the snippet needs, e.g. {% render \"card\", record: record %}";

    /// <summary>Runs Fluid's capture, then stores its output as a <see cref="FluidCapturedValue"/>.</summary>
    private static async ValueTask<Completion> CaptureAsync(CaptureStatement capture, IReadOnlyList<Statement> statements, IFluidOutput output, TextEncoder encoder, TemplateContext context)
    {
        var completion = await capture.WriteToAsync(output, encoder, context);
        if (context.GetValue(capture.Identifier) is StringValue { Encode: false } captured)
        {
            context.SetValue(capture.Identifier, new FluidCapturedValue(captured.ToStringValue(context)));
        }

        return completion;
    }

    /// <summary>
    /// Renders a section's template in a child scope that adds its data arguments, <c>variant</c> and <c>fields</c>.
    /// Argument values are evaluated first, in the caller's scope, so loop variables and assigned values can be passed.
    /// </summary>
    private static async ValueTask<Completion> RenderSectionAsync(SectionTag tag, IFluidOutput output, TextEncoder encoder, TemplateContext context)
    {
        var name = (await tag.Name.EvaluateAsync(context)).ToStringValue(context);
        string? id = null;
        var arguments = new List<(string Name, FluidValue Value)>();
        foreach (var argument in tag.Arguments)
        {
            var value = await argument.Value.EvaluateAsync(context);
            if (argument.Name == SectionPlacement.IdArgument)
            {
                id = value.ToStringValue(context);
            }
            else
            {
                arguments.Add((argument.Name, value));
            }
        }

        var request = FluidTemplateEngine.CurrentRequest(context);
        if (request.Sections(name, id) is not { } section)
        {
            throw new TemplateRenderFailure($"{{% section \"{name}\" %}}: there is no component \"{name}\".");
        }

        // Counts toward MaxRecursion and isolates the section like {% render %}.
        using var recursion = context.EnterRenderTagScope();
        using var scope = context.EnterScope(ScopeBehavior.Local);
        foreach (var (argumentName, value) in arguments)
        {
            context.SetValue(argumentName, value);
        }

        // Set last, so they win even if a reserved name slipped past compiling.
        context.SetValue("variant", StringValue.Create(section.Variant));
        // Not copied: a copy would turn HtmlFragment values into plain objects, and templates can't change JSON nodes.
        context.SetValue("fields", FluidValue.Create(section.Fields, context.Options));
        await FluidTemplateEngine.Unwrap(section.Template).Parsed.RenderAsync(output, encoder, context);
        return Completion.Normal;
    }

    private static ValueTask<Completion> WriteThemeStyles(IFluidOutput output, TextEncoder encoder, TemplateContext context)
    {
        output.Write(FluidTemplateEngine.CurrentRequest(context).Styles);
        return Statement.Normal();
    }
}

/// <summary>
/// Fluid's parser with the <c>{% section %}</c> syntax added. Its building blocks (<c>Primary</c>, <c>Identifier</c>,
/// <c>Comma</c>, …) are protected in Fluid 3.0, so the syntax is built in a subclass.
/// </summary>
internal sealed class ThemeFluidParser : FluidParser
{
    public ThemeFluidParser(FluidParserOptions options)
        : base(options)
    {
        // "name" then any number of ", key: value". Values take no filters, like {% render %} arguments.
        var argument = Comma.SkipAnd(Identifier).AndSkip(Colon).And(Primary)
            .Then(pair => new SectionArgument(pair.Item1, pair.Item2));
        SectionTagSyntax = FilterExpression.And(ZeroOrMany(argument))
            .Then(parts => new SectionTag(parts.Item1, parts.Item2));
    }

    public Parlot.Fluent.Parser<SectionTag> SectionTagSyntax { get; }
}

/// <summary>A parsed <c>{% section %}</c> tag.</summary>
internal sealed record SectionTag(Expression Name, IReadOnlyList<SectionArgument> Arguments);

/// <summary>One <c>key: value</c> argument of a <c>{% section %}</c> tag.</summary>
internal sealed record SectionArgument(string Name, Expression Value);

/// <summary>A failure our own tags raise during a render; reported as <c>render.error</c>.</summary>
internal sealed class TemplateRenderFailure(string message) : Exception(message);
