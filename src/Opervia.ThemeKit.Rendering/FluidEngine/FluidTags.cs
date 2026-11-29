using System.Text.Encodings.Web;
using Fluid;
using Fluid.Ast;
using Fluid.Values;

namespace Opervia.ThemeKit.Rendering.FluidEngine;

/// <summary><c>{% section "name" %}</c> and <c>{% theme_styles %}</c> (spec §5.5) on Fluid.</summary>
internal static class FluidTags
{
    public const string Section = "section";
    public const string ThemeStyles = "theme_styles";

    public static void Register(FluidParser parser)
    {
        parser.RegisterExpressionTag(Section, RenderSectionAsync);
        parser.RegisterEmptyTag(ThemeStyles, WriteThemeStyles);
    }

    /// <summary>Renders a section's template in a child scope that adds <c>variant</c> and <c>fields</c>.</summary>
    private static async ValueTask<Completion> RenderSectionAsync(Expression nameExpression, IFluidOutput output, TextEncoder encoder, TemplateContext context)
    {
        var name = (await nameExpression.EvaluateAsync(context)).ToStringValue(context);
        var request = FluidTemplateEngine.CurrentRequest(context);
        if (request.Sections(name) is not { } section)
        {
            throw new TemplateRenderFailure($"{{% section \"{name}\" %}}: there is no component \"{name}\".");
        }

        // Counts toward MaxRecursion and isolates the section like {% render %}.
        using var recursion = context.EnterRenderTagScope();
        using var scope = context.EnterScope(ScopeBehavior.Local);
        context.SetValue("variant", StringValue.Create(section.Variant));
        context.SetValue("fields", FluidValue.Create(section.Fields.DeepClone(), context.Options));
        await FluidTemplateEngine.Unwrap(section.Template).Parsed.RenderAsync(output, encoder, context);
        return Completion.Normal;
    }

    private static ValueTask<Completion> WriteThemeStyles(IFluidOutput output, TextEncoder encoder, TemplateContext context)
    {
        output.Write(FluidTemplateEngine.CurrentRequest(context).Styles);
        return Statement.Normal();
    }
}

/// <summary>A failure our own tags raise during a render; reported as <c>render.error</c>.</summary>
internal sealed class TemplateRenderFailure(string message) : Exception(message);
