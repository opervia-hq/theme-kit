namespace Opervia.ThemeKit.Format;

/// <summary>
/// One problem found in a theme. <paramref name="Path"/> is relative to the theme root,
/// uses forward slashes, and ends in <c>:line</c> when the line is known.
/// </summary>
public sealed record Problem(string Path, string Code, string Message)
{
    public override string ToString() => $"{Path}: {Code}: {Message}";
}

/// <summary>Stable problem codes (AGENTS.md §7).</summary>
public static class ProblemCodes
{
    public const string ThemeMissingManifest = "theme.missing_manifest";
    public const string ThemeInvalidJson = "theme.invalid_json";
    public const string LayoutInvalidFrontMatter = "layout.invalid_front_matter";
}
