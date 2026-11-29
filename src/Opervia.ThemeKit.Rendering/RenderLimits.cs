namespace Opervia.ThemeKit.Rendering;

/// <summary>
/// Sandbox limits (AGENTS.md §6.3). <see cref="Default"/> holds the required values; Fluid's own
/// defaults are unlimited, so these are always applied.
/// </summary>
public sealed record RenderLimits
{
    public static RenderLimits Default { get; } = new();

    public int MaxRecursion { get; init; } = 20;
    public int MaxSteps { get; init; } = 100_000;
    public int MaxOutputSize { get; init; } = 5_000_000;
    public int MaxCollectionSize { get; init; } = 10_000;

    /// <summary>Largest template source accepted at compile time, in UTF-8 bytes (200 KB).</summary>
    public int MaxTemplateBytes { get; init; } = 200 * 1024;

    /// <summary>Wall-clock deadline for one render. Zero or less cancels at once.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(2);
}
