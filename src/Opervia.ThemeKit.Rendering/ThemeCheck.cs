using Opervia.ThemeKit.Format;

namespace Opervia.ThemeKit.Rendering;

/// <summary>
/// Result of <see cref="ThemeCheck.Run(string, RenderLimits?)"/>. <see cref="Renderer"/> is set only when there are no
/// errors (warnings are allowed); <see cref="Theme"/> is set whenever <c>theme.json</c> could be read.
/// </summary>
public sealed record ThemeCheckResult
{
    internal ThemeCheckResult(Theme? theme, ThemeRenderer? renderer, IReadOnlyList<Problem> problems, ThemeFiles? files = null,
        ThemePackageInfo? package = null, string? folder = null)
    {
        Theme = theme;
        Renderer = renderer;
        Problems = problems;
        Files = files;
        Package = package;
        Folder = folder;
    }

    /// <summary>The theme, for <see cref="SiteResolver.Resolve"/>; null when <c>theme.json</c> couldn't be read.</summary>
    public Theme? Theme { get; }

    /// <summary>Renders the theme's layouts; null when the theme has errors.</summary>
    public ThemeRenderer? Renderer { get; }

    public IReadOnlyList<Problem> Problems { get; }

    /// <summary>For a package: its checked contents, e.g. to serve its assets. Null for a theme folder.</summary>
    internal ThemeFiles? Files { get; }

    /// <summary>For a theme folder: its path. Null for a package.</summary>
    internal string? Folder { get; }

    /// <summary>
    /// For a package that was accepted: what its <c>package.json</c> says (name, version, format version, the tool that
    /// wrote it). Null for a theme folder, and for a package that was refused.
    /// </summary>
    public ThemePackageInfo? Package { get; }

    /// <summary>
    /// A file from the theme's <c>assets/</c> folder, with the dev server's content type, or null when there is none.
    /// Works whether or not the theme has errors; a refused package has no assets.
    /// </summary>
    /// <param name="assetPath">The path relative to <c>assets/</c>, with forward slashes, e.g. <c>img/logo.png</c>: a
    /// <see cref="ThemeRequest.AssetPath"/> from <see cref="ThemeRoutes.Match(string)"/>. A path with an empty, <c>.</c> or
    /// <c>..</c> segment, or a segment holding <c>\</c>, a colon or NUL, finds nothing.</param>
    public ThemeAsset? FindAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        return Files is { } files ? ThemeAssets.FromFiles(files, assetPath)
            : Folder is { } folder ? ThemeAssets.FromFolder(folder, assetPath)
            : null;
    }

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

    /// <summary>
    /// Checks a package held in memory or read from anywhere, e.g. object storage, exactly as
    /// <see cref="Run(string, RenderLimits?)"/> checks a <c>.optheme</c> file: first as a package, and if it is refused,
    /// those are the only problems and nothing in it is loaded. The stream is read to its end and not disposed.
    /// </summary>
    /// <param name="package">The package's bytes. A stream that can't seek is copied into memory first.</param>
    /// <param name="packageName">The package's name, the path of problems about the archive as a whole, e.g. <c>automobile-0.1.0.optheme</c>.</param>
    /// <param name="limits">The limits the returned renderer renders with; <see cref="RenderLimits.Default"/> when null.</param>
    public static ThemeCheckResult Run(Stream package, string packageName, RenderLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrWhiteSpace(packageName);
        return Run(package, packageName, limits is null ? TemplateEngine.Default : TemplateEngine.Create(limits));
    }

    /// <summary>As <see cref="Run(string, RenderLimits?)"/>, with a given engine.</summary>
    internal static ThemeCheckResult Run(string themePath, ITemplateEngine engine)
    {
        if (ThemePackage.IsPackagePath(themePath) && !Directory.Exists(themePath))
        {
            return Checked(ThemePackage.ReadFile(themePath), engine);
        }

        return Check(ThemeLoader.Load(themePath), engine, null, null, Path.GetFullPath(themePath));
    }

    /// <summary>As <see cref="Run(Stream, string, RenderLimits?)"/>, with a given engine.</summary>
    internal static ThemeCheckResult Run(Stream package, string packageName, ITemplateEngine engine)
    {
        if (package.CanSeek)
        {
            return Checked(ThemePackage.Read(package, packageName), engine);
        }

        using var copy = new MemoryStream();
        package.CopyTo(copy);
        copy.Position = 0;
        return Checked(ThemePackage.Read(copy, packageName), engine);
    }

    /// <summary>Checks a theme held in memory, e.g. a package's contents.</summary>
    internal static ThemeCheckResult Run(ThemeFiles files, ITemplateEngine? engine = null) =>
        Check(ThemeLoader.Load(files), engine, files, null, null);

    private static ThemeCheckResult Checked(ThemePackageReadResult read, ITemplateEngine engine) =>
        read.Files is { } files
            ? Check(ThemeLoader.Load(files), engine, files, read.Info, null)
            : new ThemeCheckResult(null, null, read.Problems);

    private static ThemeCheckResult Check(ThemeLoadResult loaded, ITemplateEngine? engine, ThemeFiles? files, ThemePackageInfo? package, string? folder)
    {
        var problems = new List<Problem>(ThemeValidator.Validate(loaded));
        if (loaded.Theme is not { } theme)
        {
            return new ThemeCheckResult(null, null, problems, files, package, folder);
        }

        // Compile even when the JSON has problems, so template problems are reported in the same run.
        var compiled = ThemeRenderer.Compile(theme, engine);
        problems.AddRange(compiled.Problems);
        return new ThemeCheckResult(theme, problems.Any(p => p.IsError) ? null : compiled.Renderer, problems, files, package, folder);
    }
}
