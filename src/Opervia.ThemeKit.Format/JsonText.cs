using System.Text.Json;
using System.Text.Json.Nodes;

namespace Opervia.ThemeKit.Format;

/// <summary>What <see cref="JsonText.Read"/> found.</summary>
internal enum JsonTextKind
{
    /// <summary>Not a JSON string: missing, null, a number, a boolean, an object or an array.</summary>
    NotText,

    /// <summary>A string that is valid UTF-16.</summary>
    Valid,

    /// <summary>
    /// A string that isn't valid UTF-16: a lone surrogate, escaped in JSON (<c>"\ud800"</c>) or put in a node by code.
    /// </summary>
    Invalid,
}

/// <summary>
/// Reads a string from untrusted data without throwing. System.Text.Json parses an escaped lone surrogate, but then
/// throws when the value is read as a string, through <c>GetValue&lt;string&gt;</c>, <c>TryGetValue&lt;string&gt;</c>
/// and even <c>ToJsonString</c>.
/// </summary>
internal static class JsonText
{
    /// <param name="text">The string when <see cref="JsonTextKind.Valid"/>; empty otherwise.</param>
    public static JsonTextKind Read(JsonNode? value, out string text)
    {
        text = "";
        if (value is not JsonValue scalar || scalar.GetValueKind() != JsonValueKind.String)
        {
            return JsonTextKind.NotText;
        }

        string read;
        try
        {
            read = scalar.GetValue<string>();
        }
        catch (InvalidOperationException)
        {
            return JsonTextKind.Invalid;
        }

        if (!IsValidUtf16(read))
        {
            return JsonTextKind.Invalid;
        }

        text = read;
        return JsonTextKind.Valid;
    }

    /// <summary>Whether <paramref name="text"/> is valid UTF-16: every surrogate is part of a high-then-low pair.</summary>
    public static bool IsValidUtf16(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return false;
            }
        }

        return true;
    }
}
