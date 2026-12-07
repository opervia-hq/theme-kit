using System.Text.Json;
using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary>Result of <see cref="DataLoader.Load"/>. <see cref="Data"/> is null when the file is not a JSON object.</summary>
public sealed record DataLoadResult(JsonObject? Data, IReadOnlyList<Problem> Problems);

/// <summary>
/// Reads a data file (spec §5.7), e.g. <c>{ "inventory": [ … ] }</c>. Data usually comes from an API the theme
/// author doesn't control: it is parsed as plain JSON with the same strict rules as theme files, never bound to .NET types.
/// </summary>
public static class DataLoader
{
    public const string DefaultFileName = "data.json";

    /// <summary>The second place a theme folder may keep sample data: <c>dev/data.json</c>.</summary>
    public const string DevFileName = "dev/data.json";

    /// <summary>
    /// The sample data file for a theme folder when none is given: its <c>data.json</c>, else its <c>dev/data.json</c>, else
    /// null. A package has none: its folder isn't a theme folder.
    /// </summary>
    public static string? DefaultFile(string themePath)
    {
        if (!Directory.Exists(themePath))
        {
            return null;
        }

        return new[] { DefaultFileName, DevFileName }.Select(name => Path.Combine(themePath, name)).FirstOrDefault(File.Exists);
    }

    private static readonly JsonDocumentOptions Options = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    /// <summary>Reads a data file. Problems use the file's name as their path.</summary>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    public static DataLoadResult Load(string dataFile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataFile);
        if (!File.Exists(dataFile))
        {
            throw new FileNotFoundException($"Data file not found: {Path.GetFullPath(dataFile)}", dataFile);
        }

        return Parse(File.ReadAllText(dataFile), Path.GetFileName(dataFile));
    }

    /// <summary>Parses data JSON; <paramref name="path"/> is used in problems.</summary>
    public static DataLoadResult Parse(string json, string path = DefaultFileName)
    {
        try
        {
            return JsonNode.Parse(json, documentOptions: Options) is JsonObject data
                ? new DataLoadResult(data, [])
                : new DataLoadResult(null, [new Problem(path, ProblemCodes.DataInvalidJson, "The data must be a JSON object, e.g. { \"inventory\": [ … ] }.")]);
        }
        catch (JsonException ex)
        {
            return new DataLoadResult(null, [StrictJson.ToProblem(ex, path, firstLine: 1, ProblemCodes.DataInvalidJson)]);
        }
    }
}
