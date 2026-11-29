using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary>A single site's values: <c>site.json</c> (spec §5.7). Not yet checked against a theme.</summary>
public sealed record SiteConfig
{
    public static SiteConfig Empty { get; } = new();

    /// <summary>Token values keyed by token name, e.g. <c>"color.primary": "#0055AA"</c>.</summary>
    public IReadOnlyDictionary<string, string> Tokens { get; init; } = new Dictionary<string, string>();

    /// <summary>Brand values keyed by brand slot; any JSON value (an image is <c>{url, alt, width, height}</c>).</summary>
    public IReadOnlyDictionary<string, JsonNode?> Brand { get; init; } = new Dictionary<string, JsonNode?>();

    /// <summary>Per-section variant and field values keyed by component name.</summary>
    public IReadOnlyDictionary<string, SectionValues> Sections { get; init; } = new Dictionary<string, SectionValues>();
}

/// <summary>Result of <see cref="SiteLoader.Load"/>. <see cref="Site"/> is null when the file is not valid JSON.</summary>
public sealed record SiteLoadResult(SiteConfig? Site, IReadOnlyList<Problem> Problems);

public static class SiteLoader
{
    public const string DefaultFileName = "site.json";

    /// <summary>Reads a site file. Problems use the file's name as their path.</summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public static SiteLoadResult Load(string siteFile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteFile);
        if (!File.Exists(siteFile))
        {
            throw new FileNotFoundException($"Site file not found: {Path.GetFullPath(siteFile)}", siteFile);
        }

        return Parse(File.ReadAllText(siteFile), Path.GetFileName(siteFile));
    }

    /// <summary>Parses site JSON; <paramref name="path"/> is used in problems.</summary>
    public static SiteLoadResult Parse(string json, string path = DefaultFileName)
    {
        var problems = new List<Problem>();
        var site = StrictJson.Parse<SiteConfig>(json, path, firstLine: 1, ProblemCodes.SiteInvalidJson, problems);
        return new SiteLoadResult(site, problems);
    }
}
