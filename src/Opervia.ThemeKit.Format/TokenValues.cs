using System.Text.RegularExpressions;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// Token names and values (spec §5.2). Values are written into a <c>&lt;style&gt;</c> element,
/// so every rule is an allow-list: anything not matched is rejected (AGENTS.md §6.6).
/// </summary>
public static partial class TokenValues
{
    public static IReadOnlySet<string> Types { get; } = new HashSet<string>(StringComparer.Ordinal) { "color", "length", "font", "choice" };

    /// <summary>Lowercase letters and digits in parts separated by single dots or hyphens, e.g. <c>color.primary</c>.</summary>
    public static bool IsValidName(string name) => NamePattern().IsMatch(name);

    /// <summary>Whether <paramref name="value"/> has the right form for a token of <paramref name="type"/>, ignoring options.</summary>
    public static bool IsWellFormed(string type, string value) => type switch
    {
        "color" => ColorPattern().IsMatch(value),
        "length" => LengthPattern().IsMatch(value),
        "font" or "choice" => WordsPattern().IsMatch(value),
        _ => false,
    };

    /// <summary><c>choice</c> values must be one of <c>options</c>; <c>font</c> values must be when options are given.</summary>
    public static bool IsInOptions(TokenDefinition token, string value) => token.Type switch
    {
        "choice" => token.Options?.Contains(value) ?? false,
        "font" => token.Options?.Contains(value) ?? true,
        _ => true,
    };

    [GeneratedRegex(@"^[a-z0-9]+(?:[.-][a-z0-9]+)*\z")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})\z")]
    private static partial Regex ColorPattern();

    [GeneratedRegex(@"^\d+(?:\.\d+)?(?:px|rem|em|%)\z")]
    private static partial Regex LengthPattern();

    /// <summary>Font names and choices: letters, digits, spaces, commas, hyphens, underscores.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9_-][A-Za-z0-9 ,_-]*\z")]
    private static partial Regex WordsPattern();
}
