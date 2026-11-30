using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering;

/// <summary>
/// Result of <see cref="ThemeCheck.Run"/>. <see cref="Renderer"/> is set only when there are no errors (warnings are
/// allowed); <see cref="Theme"/> is set whenever <c>theme.json</c> could be read.
/// </summary>
public sealed record ThemeCheckResult(Theme? Theme, ThemeRenderer? Renderer, IReadOnlyList<Problem> Problems)
{
    /// <summary>No errors. Warnings don't make a theme invalid.</summary>
    public bool IsValid => !Problems.Any(p => p.IsError);

    public IEnumerable<Problem> Errors => Problems.Where(p => p.IsError);

    public IEnumerable<Problem> Warnings => Problems.Where(p => !p.IsError);
}

/// <summary>
/// A full validation (AGENTS.md §7): load + validate + compile, reporting every problem from all three.
/// The one entry point the CLI and other front ends use, so they all agree on what "valid" means.
/// </summary>
public static class ThemeCheck
{
    /// <exception cref="DirectoryNotFoundException">The theme directory does not exist.</exception>
    public static ThemeCheckResult Run(string themeDirectory, ITemplateEngine? engine = null)
    {
        var loaded = ThemeLoader.Load(themeDirectory);
        var problems = new List<Problem>(ThemeValidator.Validate(loaded));
        if (loaded.Theme is not { } theme)
        {
            return new ThemeCheckResult(null, null, problems);
        }

        // Compile even when the JSON has problems, so template problems are reported in the same run.
        var compiled = ThemeRenderer.Compile(theme, engine);
        problems.AddRange(compiled.Problems);
        return new ThemeCheckResult(theme, problems.Any(p => p.IsError) ? null : compiled.Renderer, problems);
    }
}
