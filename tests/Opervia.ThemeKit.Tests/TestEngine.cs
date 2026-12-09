using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests;

/// <summary>
/// The engine in-process tests render with: the production limits, except a 30 s deadline instead of 2 s, so a slow or
/// busy machine never turns an ordinary render into <c>render.timeout</c>. Tests about the deadline set their own small
/// limit and a template that can't finish in it on any machine (<see cref="SandboxTests"/>). The production default is
/// unchanged and has its own test.
/// </summary>
internal static class TestEngine
{
    public static RenderLimits Limits { get; } = RenderLimits.Default with { Timeout = TimeSpan.FromSeconds(30) };

    public static ITemplateEngine Instance { get; } = TemplateEngine.Create(Limits);
}
