using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Opervia.ThemeKit.Format;

/// <summary>A file to create, with its path relative to the theme root (forward slashes).</summary>
internal sealed record ScaffoldFile(string Path, string Content);

/// <summary>
/// The files for a new component: <c>components/&lt;name&gt;/&lt;name&gt;.liquid</c> and its schema. The result
/// validates with no problems and no warnings. Writing the files is up to the caller.
/// </summary>
internal static partial class ComponentScaffold
{
    public const int MaxNameLength = 64;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>Lowercase letters and digits in parts joined by single hyphens, starting with a letter, e.g. <c>promo-banner</c>.</summary>
    public static bool IsValidName(string name) =>
        name.Length <= MaxNameLength && Name().IsMatch(name);

    /// <exception cref="ArgumentException">The name or a variant breaks <see cref="IsValidName"/>, or variants repeat.</exception>
    public static IReadOnlyList<ScaffoldFile> Files(string name, IReadOnlyList<string>? variants = null)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException($"\"{name}\" is not a valid component name: use lowercase letters and digits in parts joined by hyphens, starting with a letter, at most {MaxNameLength} characters (e.g. promo-banner).", nameof(name));
        }

        variants = variants is { Count: > 0 } ? variants : ["default"];
        if (variants.FirstOrDefault(v => !IsValidName(v)) is { } badVariant)
        {
            throw new ArgumentException($"\"{badVariant}\" is not a valid variant name: same rule as component names.", nameof(variants));
        }

        if (variants.Distinct(StringComparer.Ordinal).Count() != variants.Count)
        {
            throw new ArgumentException("Variants must not repeat.", nameof(variants));
        }

        var schema = new JsonObject
        {
            ["name"] = name,
            ["variants"] = new JsonArray(variants.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray()),
            ["fields"] = new JsonObject
            {
                ["headline"] = new JsonObject { ["type"] = "text", ["maxLength"] = 70, ["default"] = Title(name) },
                ["link"] = new JsonObject { ["type"] = "link", ["default"] = "/" },
            },
        };

        var template = $$$"""
            <section class="{{{name}}} {{{name}}}--{{ variant }}">
              <h2>{{ fields.headline }}</h2>
              <a href="{{ fields.link | safe_url }}">Learn more</a>
            </section>

            """;

        return
        [
            new ScaffoldFile($"components/{name}/{name}.liquid", template),
            new ScaffoldFile($"components/{name}/{name}.schema.json", schema.ToJsonString(Indented) + "\n"),
        ];
    }

    /// <summary><c>promo-banner</c> → <c>Promo banner</c>.</summary>
    private static string Title(string name)
    {
        var words = name.Replace('-', ' ');
        return char.ToUpperInvariant(words[0]) + words[1..];
    }

    [GeneratedRegex(@"^[a-z][a-z0-9]*(?:-[a-z0-9]+)*$")]
    private static partial Regex Name();
}
