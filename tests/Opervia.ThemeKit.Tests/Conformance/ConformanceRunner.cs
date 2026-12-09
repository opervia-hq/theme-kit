using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Opervia.ThemeKit.Format;
using Opervia.ThemeKit.Rendering;

namespace Opervia.ThemeKit.Tests.Conformance;

/// <summary>
/// Runs one conformance case (spec/theme-format.md, "Conformance"): <c>theme/</c>, <c>site.json</c>,
/// <c>data.json</c>, <c>request.json</c> and <c>expected.html</c>. Uses only the public Format and Rendering API, the
/// same path the CLI takes, so the suite is the contract any <see cref="ITemplateEngine"/> must pass.
/// </summary>
internal static partial class ConformanceRunner
{
    public const string ThemeFolder = "theme";
    public const string SiteFile = "site.json";
    public const string DataFile = "data.json";
    public const string RequestFile = "request.json";
    public const string ExpectedFile = "expected.html";

    private static readonly HashSet<string> RequestProperties = ["layout", "key", "url", "problems", "package"];

    /// <summary>Null when the case passes; otherwise why it failed.</summary>
    /// <param name="engine">The engine under test; by default <see cref="TestEngine.Instance"/>, so a slow machine can't time a case out.</param>
    public static async Task<string?> RunAsync(string caseDirectory, ITemplateEngine? engine = null)
    {
        engine ??= TestEngine.Instance;
        foreach (var required in new[] { ThemeFolder, RequestFile, ExpectedFile })
        {
            var path = Path.Combine(caseDirectory, required);
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                return $"missing {required}";
            }
        }

        if (ReadRequest(Path.Combine(caseDirectory, RequestFile), out var failure) is not { } request)
        {
            return $"{RequestFile}: {failure}";
        }

        var problems = new List<Problem>();
        var themeDirectory = Path.Combine(caseDirectory, ThemeFolder);
        ThemeCheckResult check;
        if (request.Package is { } package)
        {
            // Package the theme, compare the package's SHA-256, then check and render the theme as packaged.
            var files = ThemeFiles.FromFolder(themeDirectory);
            var loaded = ThemeLoader.Load(themeDirectory);
            if (files.Problems.Count > 0 || loaded.Theme is null)
            {
                return $"the theme can't be packaged:{Lines(files.Problems.Concat(loaded.Problems))}";
            }

            var bytes = ThemePackage.Create(loaded.Theme.Manifest, files.Files, package.ThemeKit);
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (sha256 != package.Sha256)
            {
                return $"the package's SHA-256 differs.\nexpected: {package.Sha256}\nactual:   {sha256}\nentries:{Lines(files.Files.Paths)}";
            }

            var read = ThemePackage.Read(new MemoryStream(bytes));
            if (read.Files is null)
            {
                return $"the package can't be read back:{Lines(read.Problems)}";
            }

            check = ThemeCheck.Run(read.Files, engine);
        }
        else
        {
            check = ThemeCheck.Run(themeDirectory, engine);
        }

        problems.AddRange(check.Problems);
        if (check.Renderer is not { } renderer)
        {
            return $"the theme has errors:{Lines(problems)}";
        }

        var site = SiteConfig.Empty;
        var sitePath = Path.Combine(caseDirectory, SiteFile);
        if (File.Exists(sitePath))
        {
            var loaded = SiteLoader.Load(sitePath);
            if (loaded.Site is null)
            {
                return $"{SiteFile} could not be read:{Lines(loaded.Problems)}";
            }

            site = loaded.Site;
        }

        var resolution = SiteResolver.Resolve(check.Theme!, site, SiteFile, renderer.SectionIds);
        problems.AddRange(resolution.Problems);

        var data = new JsonObject();
        var dataPath = Path.Combine(caseDirectory, DataFile);
        if (File.Exists(dataPath))
        {
            var loaded = DataLoader.Load(dataPath);
            if (loaded.Data is null)
            {
                return $"{DataFile} could not be read:{Lines(loaded.Problems)}";
            }

            data = loaded.Data;

            // As `render` does: sample data is checked against the theme's data schemas (warnings only).
            problems.AddRange(DataChecker.Check(check.Theme!, data, DataFile));
        }

        RenderResult result;
        try
        {
            result = await renderer.RenderAsync(request.Layout, resolution.Site with { Url = request.Url }, data, request.Key);
        }
        catch (RenderNotFoundException ex)
        {
            return ex.Message;
        }

        problems.AddRange(result.Problems);
        if (result.Html is not { } html)
        {
            return $"the render failed:{Lines(problems)}";
        }

        var actualProblems = problems.Select(p => $"{p.Path}: {p.Code}").Order(StringComparer.Ordinal).ToList();
        var expectedProblems = request.Problems.Order(StringComparer.Ordinal).ToList();
        if (!actualProblems.SequenceEqual(expectedProblems))
        {
            return $"problems differ.\nexpected:{Lines(expectedProblems)}\nactual:{Lines(problems)}";
        }

        var expected = NormalizeHtml(await File.ReadAllTextAsync(Path.Combine(caseDirectory, ExpectedFile)));
        var actual = NormalizeHtml(html);
        return expected == actual ? null : Difference(expected, actual);
    }

    /// <summary>
    /// The comparison rule: every run of whitespace becomes one space, whitespace between a <c>&gt;</c> and the next
    /// <c>&lt;</c> is removed, and the ends are trimmed. Everything else, including comments and attribute order, must match.
    /// </summary>
    public static string NormalizeHtml(string html) =>
        BetweenTags().Replace(Whitespace().Replace(html, " "), "><").Trim();

    private sealed record Request(string Layout, string? Key, string? Url, IReadOnlyList<string> Problems, PackageRequest? Package);

    /// <param name="ThemeKit">The <c>themeKit</c> written into <c>package.json</c>, so the expected hash doesn't depend on the kit's version.</param>
    /// <param name="Sha256">The package's expected SHA-256, lowercase hex.</param>
    private sealed record PackageRequest(string ThemeKit, string Sha256);

    private static Request? ReadRequest(string path, out string failure)
    {
        failure = "";
        JsonObject? json;
        try
        {
            json = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        }
        catch (JsonException ex)
        {
            failure = ex.Message;
            return null;
        }

        if (json is null)
        {
            failure = "must be a JSON object";
            return null;
        }

        if (json.Select(p => p.Key).FirstOrDefault(name => !RequestProperties.Contains(name)) is { } unknown)
        {
            failure = $"unknown property \"{unknown}\" (allowed: {string.Join(", ", RequestProperties)})";
            return null;
        }

        if (json["layout"] is not JsonValue layoutValue || !layoutValue.TryGetValue<string>(out var layout))
        {
            failure = "\"layout\" must be a string";
            return null;
        }

        if (!OptionalString(json, "key", out var key, ref failure) || !OptionalString(json, "url", out var url, ref failure))
        {
            return null;
        }

        var problems = new List<string>();
        if (json["problems"] is { } problemsNode)
        {
            if (problemsNode is not JsonArray array)
            {
                failure = "\"problems\" must be a list of \"path: code\" strings";
                return null;
            }

            foreach (var item in array)
            {
                if (item is not JsonValue value || !value.TryGetValue<string>(out var problem))
                {
                    failure = "\"problems\" must be a list of \"path: code\" strings";
                    return null;
                }

                problems.Add(problem);
            }
        }

        PackageRequest? package = null;
        if (json["package"] is { } packageNode)
        {
            if (packageNode is not JsonObject packageObject
                || packageObject.Count != 2
                || packageObject["themeKit"] is not JsonValue kitValue || !kitValue.TryGetValue<string>(out var themeKit)
                || packageObject["sha256"] is not JsonValue hashValue || !hashValue.TryGetValue<string>(out var sha256))
            {
                failure = "\"package\" must be { \"themeKit\": \"<version>\", \"sha256\": \"<lowercase hex>\" }";
                return null;
            }

            package = new PackageRequest(themeKit, sha256);
        }

        return new Request(layout, key, url, problems, package);
    }

    private static bool OptionalString(JsonObject json, string name, out string? value, ref string failure)
    {
        value = null;
        if (json[name] is not { } node)
        {
            return true;
        }

        if (node is not JsonValue text || !text.TryGetValue(out value))
        {
            failure = $"\"{name}\" must be a string";
            return false;
        }

        return true;
    }

    private static string Difference(string expected, string actual)
    {
        var at = 0;
        while (at < expected.Length && at < actual.Length && expected[at] == actual[at])
        {
            at++;
        }

        var from = Math.Max(0, at - 40);
        return $"HTML differs at normalized character {at}.\nexpected: …{Excerpt(expected)}…\nactual:   …{Excerpt(actual)}…";

        string Excerpt(string text) => text[Math.Min(from, text.Length)..Math.Min(at + 40, text.Length)];
    }

    private static string Lines<T>(IEnumerable<T> items) => string.Concat(items.Select(item => $"\n  {item}"));

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@">\s+<")]
    private static partial Regex BetweenTags();
}
