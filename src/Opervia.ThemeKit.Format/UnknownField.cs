using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// A field name in a site's <c>sections</c> or a theme's <c>defaults</c> that the component's schema doesn't declare
/// (<c>site.unknown_field</c>, <c>defaults.unknown_field</c>, both warnings).
/// </summary>
/// <param name="Path">The name's place below <c>fields</c>, e.g. <c>lable</c> or <c>links[2].lable</c>.</param>
/// <param name="Name">The unknown name itself, e.g. <c>lable</c>.</param>
/// <param name="List">For a name inside a list item, the list field's name; otherwise null.</param>
/// <param name="Known">The names declared there: the component's fields, or the list item's.</param>
internal sealed record UnknownField(string Path, string Name, string? List, IReadOnlyCollection<string> Known)
{
    /// <summary>
    /// The field names in <paramref name="fields"/> that <paramref name="schema"/> doesn't declare, and the item field
    /// names in each object item of a <c>list</c> field's array that its <c>item</c> doesn't declare. Values that aren't
    /// arrays of objects are left to the checks for their own type.
    /// </summary>
    public static IEnumerable<UnknownField> Find(ComponentSchema schema, IReadOnlyDictionary<string, JsonNode?> fields)
    {
        foreach (var (name, value) in fields)
        {
            if (!schema.Fields.TryGetValue(name, out var field))
            {
                yield return new UnknownField(name, name, null, schema.Fields.Keys.ToList());
                continue;
            }

            if (field is not { Type: "list", Item: { } item } || value is not JsonArray items)
            {
                continue;
            }

            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is not JsonObject entry)
                {
                    continue;
                }

                foreach (var (itemName, _) in entry)
                {
                    if (!item.ContainsKey(itemName))
                    {
                        yield return new UnknownField($"{name}[{i}].{itemName}", itemName, name, item.Keys.ToList());
                    }
                }
            }
        }
    }

    /// <summary>The problem message, e.g. <c>sections.hero.fields.headlin: component "hero" has no field "headlin" (its fields: headline, image).</c></summary>
    /// <param name="where">The entry, e.g. <c>sections.hero</c> or <c>defaults.home-latest</c>.</param>
    /// <param name="component">The component the entry is for.</param>
    public string Message(string where, string component)
    {
        var owner = List is null ? $"component \"{component}\"" : $"an item of \"{List}\" in component \"{component}\"";
        var known = Known.Count == 0 ? "it has none" : $"{(List is null ? "its fields" : "item fields")}: {string.Join(", ", Known)}";
        return $"{where}.fields.{Path}: {owner} has no field \"{Name}\" ({known}). Check the spelling; the value is not checked against any field.";
    }
}
