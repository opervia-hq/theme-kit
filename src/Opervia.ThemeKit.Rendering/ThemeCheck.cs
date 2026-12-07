using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering;

/// <summary>
/// Result of <see cref="ThemeCheck.Run(string, ITemplateEngine?)"/>. <see cref="Renderer"/> is set only when there are no
/// errors (warnings are allowed); <see cref="Theme"/> is set whenever <c>theme.json</c> could be read.
/// </summary>
/// <param name="Files">For a package: its checked contents, e.g. to serve its assets. Null for a theme folder.</param>
public sealed record ThemeCheckResult(Theme? Theme, ThemeRenderer? Renderer, IReadOnlyList<Problem> Problems, ThemeFiles? Files = null)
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
    /// <summary>
    /// Checks a theme folder, or a package when <paramref name="themePath"/> ends in <c>.optheme</c> (decision 0005).
    /// A package is checked first as a package; if it is refused, those are the only problems, and nothing in it is loaded.
    /// </summary>
    /// <exception cref="DirectoryNotFoundException">The theme folder does not exist.</exception>
    /// <exception cref="FileNotFoundException">The package does not exist.</exception>
    public static ThemeCheckResult Run(string themePath, ITemplateEngine? engine = null)
    {
        if (ThemePackage.IsPackagePath(themePath) && !Directory.Exists(themePath))
        {
            var read = ThemePackage.ReadFile(themePath);
            return read.Files is { } files ? Run(files, engine) : new ThemeCheckResult(null, null, read.Problems);
        }

        return Check(ThemeLoader.Load(themePath), engine, null);
    }

    /// <summary>Checks a theme held in memory, e.g. a package's contents.</summary>
    public static ThemeCheckResult Run(ThemeFiles files, ITemplateEngine? engine = null) =>
        Check(ThemeLoader.Load(files), engine, files);

    private static ThemeCheckResult Check(ThemeLoadResult loaded, ITemplateEngine? engine, ThemeFiles? files)
    {
        var problems = new List<Problem>(ThemeValidator.Validate(loaded));
        if (loaded.Theme is not { } theme)
        {
            return new ThemeCheckResult(null, null, problems, files);
        }

        // Compile even when the JSON has problems, so template problems are reported in the same run.
        var compiled = ThemeRenderer.Compile(theme, engine);
        problems.AddRange(compiled.Problems);
        return new ThemeCheckResult(theme, problems.Any(p => p.IsError) ? null : compiled.Renderer, problems, files);
    }
}
