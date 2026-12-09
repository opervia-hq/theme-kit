using Opervia.ThemeKit.Rendering.FluidEngine;

namespace Opervia.ThemeKit.Rendering;

/// <summary>Creates the default <see cref="ITemplateEngine"/>, so callers never name the implementation.</summary>
internal static class TemplateEngine
{
    /// <summary>An engine with <see cref="RenderLimits.Default"/>. Thread-safe; share it.</summary>
    public static ITemplateEngine Default { get; } = Create();

    public static ITemplateEngine Create(RenderLimits? limits = null) => new FluidTemplateEngine(limits ?? RenderLimits.Default);
}
