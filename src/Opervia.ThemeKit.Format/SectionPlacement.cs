using System.Text.RegularExpressions;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// The rules for <c>{% section "name", id: "…", arg: value %}</c>: what an id may be, and which argument names are reserved.
/// </summary>
internal static partial class SectionPlacement
{
    /// <summary>The argument that names a placement.</summary>
    public const string IdArgument = "id";

    /// <summary>
    /// Names a section's data arguments can't use, because the section already has them (<c>fields</c>, <c>variant</c>),
    /// the layout's own variables would be hidden (<c>site</c>, <c>records</c>, <c>record</c>), or it is the placement id.
    /// </summary>
    public static IReadOnlySet<string> ReservedArguments { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        IdArgument, "fields", "variant", "site", "records", "record",
    };

    /// <summary>Lowercase letters and digits in parts joined by single hyphens, e.g. <c>home-latest</c>.</summary>
    public static bool IsValidId(string id) => IdPattern().IsMatch(id);

    [GeneratedRegex(@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z")]
    private static partial Regex IdPattern();
}
