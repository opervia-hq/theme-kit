using System.Reflection;
using System.Text.RegularExpressions;

namespace Opervia.ThemeKit.Format;

/// <summary>What <c>spec/theme-format.md</c> says about one problem code.</summary>
/// <param name="Category">The heading the code is listed under, e.g. <c>Render</c>.</param>
/// <param name="RaisedWhen">The spec's "Raised when" text, as Markdown.</param>
/// <param name="Path">The spec's "Path" text: where the problem points.</param>
internal sealed record ProblemExplanation(string Code, string Category, ProblemSeverity Severity, string RaisedWhen, string Path);

/// <summary>
/// The format specification, <c>spec/theme-format.md</c>, embedded in this assembly at build time, so every front
/// end serves the same text as the repository. The spec stays the single source: nothing here restates it.
/// </summary>
internal static partial class FormatSpec
{
    private const string ResourceName = "theme-format.md";
    private const string WarningMarker = "**Warning.** ";

    private static readonly Lazy<string> SpecText = new(Load);

    /// <summary>The whole specification, as Markdown.</summary>
    public static string Text => SpecText.Value;

    /// <summary>The spec's entry for <paramref name="code"/>, or null when the spec doesn't list it.</summary>
    public static ProblemExplanation? Explain(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var problems = Section(Text, "## Problems");
        string? category = null;
        foreach (var line in problems.Split('\n'))
        {
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                category = line[4..].Trim();
                continue;
            }

            if (category is null || !line.StartsWith($"| `{code}` |", StringComparison.Ordinal))
            {
                continue;
            }

            var cells = Cells(line);
            if (cells.Count != 3)
            {
                return null;
            }

            var raisedWhen = cells[1];
            var severity = ProblemSeverity.Error;
            if (raisedWhen.StartsWith(WarningMarker, StringComparison.Ordinal))
            {
                severity = ProblemSeverity.Warning;
                raisedWhen = raisedWhen[WarningMarker.Length..];
            }

            return new ProblemExplanation(code, category, severity, raisedWhen, cells[2]);
        }

        return null;
    }

    /// <summary>Every code listed in the spec's Problems section, in order.</summary>
    public static IReadOnlyList<string> Codes() =>
        CodeRow().Matches(Section(Text, "## Problems")).Select(m => m.Groups["code"].Value).ToList();

    /// <summary>From a level-2 heading to the next one.</summary>
    private static string Section(string text, string heading)
    {
        var start = text.IndexOf($"\n{heading}\n", StringComparison.Ordinal);
        if (start < 0)
        {
            return "";
        }

        var end = text.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        return text[start..(end < 0 ? text.Length : end)];
    }

    /// <summary>The cells of a table row, split on pipes that aren't escaped as <c>\|</c>.</summary>
    private static List<string> Cells(string row) =>
        UnescapedPipe().Split(row.Trim().Trim('|')).Select(cell => cell.Trim().Replace("\\|", "|", StringComparison.Ordinal)).ToList();

    private static string Load()
    {
        using var stream = typeof(FormatSpec).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The {ResourceName} resource is missing from {typeof(FormatSpec).Assembly.GetName().Name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    [GeneratedRegex(@"^\| `(?<code>[a-z]+\.[a-z_]+)` \|", RegexOptions.Multiline)]
    private static partial Regex CodeRow();

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex UnescapedPipe();
}
