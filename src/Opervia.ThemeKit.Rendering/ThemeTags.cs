using System.Text.Json.Nodes;
using Fluid;
using Fluid.Ast;
using Fluid.Values;
using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering;

/// <summary>What the custom tags need during one render; stored in <see cref="TemplateContext.AmbientValues"/>.</summary>
internal sealed record RenderState(
    IReadOnlyDictionary<string, IFluidTemplate> Components,
    ResolvedSite Site,
    string Styles);

/// <summary><c>{% section "name" %}</c> and <c>{% theme_styles %}</c> (spec §5.5).</summary>
internal static class ThemeTags
{
    public const string StateKey = "opervia.render";

    public static void Register(FluidParser parser)
    {
        parser.RegisterExpressionTag("section", RenderSectionAsync);
        parser.RegisterEmptyTag("theme_styles", WriteThemeStyles);
    }

    /// <summary>Renders a component in a child scope that adds <c>variant</c> and <c>fields</c>.</summary>
    private static async ValueTask<Completion> RenderSectionAsync(Expression nameExpression, IFluidOutput output, System.Text.Encodings.Web.TextEncoder encoder, TemplateContext context)
    {
        var name = (await nameExpression.EvaluateAsync(context)).ToStringValue(context);
        var state = State(context);
        if (!state.Components.TryGetValue(name, out var template))
        {
            throw new RenderException($"{{% section \"{name}\" %}}: there is no component \"{name}\".");
        }

        if (!state.Site.Sections.TryGetValue(name, out var section))
        {
            throw new RenderException($"{{% section \"{name}\" %}}: the site context has no values for this section.");
        }

        // Counts toward MaxRecursion, so a component that renders itself stops instead of overflowing.
        using var recursion = context.EnterRenderTagScope();
        using var scope = context.EnterScope(ScopeBehavior.Local);

        var fields = new JsonObject();
        foreach (var (fieldName, value) in section.Fields)
        {
            fields[fieldName] = value?.DeepClone();
        }

        context.SetValue("variant", StringValue.Create(section.Variant));
        context.SetValue("fields", FluidValue.Create(fields, context.Options));
        await template.RenderAsync(output, encoder, context);
        return Completion.Normal;
    }

    private static ValueTask<Completion> WriteThemeStyles(IFluidOutput output, System.Text.Encodings.Web.TextEncoder encoder, TemplateContext context)
    {
        output.Write(State(context).Styles);
        return Statement.Normal();
    }

    private static RenderState State(TemplateContext context) =>
        context.AmbientValues.TryGetValue(StateKey, out var state) && state is RenderState renderState
            ? renderState
            : throw new InvalidOperationException("Theme tags can only be used through ThemeRenderer.");
}
