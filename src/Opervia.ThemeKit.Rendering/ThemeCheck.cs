using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering;

/// <summary>
/// Result of <see cref="ThemeCheck.Run(string, RenderLimits?)"/>. <see cref="Renderer"/> is set only when there are no
/// errors (warnings are allowed); <see cref="Theme"/> is set whenever <c>theme.json</c> could be read.
/// </summary>
public sealed record ThemeCheckResult
{
    internal ThemeCheckResult(Theme? theme, ThemeRenderer? renderer, IReadOnlyList<Problem> problems, ThemeFiles? files = null)
    {
        Theme = theme;
        Renderer = renderer;
        Problems = problems;
        Files = files;
    }

    /// <summary>The theme, for <see cref="SiteResolver.Resolve"/>; null when <c>theme.json</c> couldn't be read.</summary>
    public Theme? Theme { get; }

    /// <summary>Renders the theme's layouts; null when the theme has errors.</summary>
    public ThemeRenderer? Renderer { get; }

    public IReadOnlyList<Problem> Problems { get; }

    /// <summary>For a package: its checked contents, e.g. to serve its assets. Null for a theme folder.</summary>
    internal ThemeFiles? Files { get; }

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
    /// <param name="limits">The limits the returned renderer renders with; <see cref="RenderLimits.Default"/> when null.</param>
    /// <exception cref="DirectoryNotFoundException">The theme folder does not exist.</exception>
    /// <exception cref="FileNotFoundException">The package does not exist.</exception>
    public static ThemeCheckResult Run(string themePath, RenderLimits? limits = null) =>
        Run(themePath, limits is null ? TemplateEngine.Default : TemplateEngine.Create(limits));

    /// <summary>As <see cref="Run(string, RenderLimits?)"/>, with a given engine.</summary>
    internal static ThemeCheckResult Run(string themePath, ITemplateEngine engine)
    {
        if (ThemePackage.IsPackagePath(themePath) && !Directory.Exists(themePath))
        {
            var read = ThemePackage.ReadFile(themePath);
            return read.Files is { } files ? Run(files, engine) : new ThemeCheckResult(null, null, read.Problems);
        }

        return Check(ThemeLoader.Load(themePath), engine, null);
    }

    /// <summary>Checks a theme held in memory, e.g. a package's contents.</summary>
    internal static ThemeCheckResult Run(ThemeFiles files, ITemplateEngine? engine = null) =>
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
