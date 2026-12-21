using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Opervia.ThemeKit.Format;

/// <summary>
/// The record key rule (decision 0006): a requested key matches a record when the record's key value, written as text,
/// equals it exactly (ordinal). The same rule serves <c>render --key</c>, <c>dev</c> and <c>render_layout</c>, which all
/// render through the renderer, and <see cref="ThemePages.List"/>, which lists the record pages it can render.
/// </summary>
internal static partial class RecordKey
{
    /// <summary>The most digits a plain number may have before, and after, its point.</summary>
    public const int MaxDigits = 28;

    public static bool Matches(JsonNode? value, string requested) => Text(value) is { } text && text == requested;

    /// <summary>
    /// The key value as text, or null when it can never match: a string as it is, or null when it isn't valid UTF-16 (a
    /// lone surrogate, escaped in JSON such as <c>"\ud800"</c> or put in a node by code); a number in plain decimal form
    /// (no exponent, no <c>+</c>, no leading zeros, no trailing zeros after the point, <c>-</c> only when not zero), or
    /// null when that form would need more than <see cref="MaxDigits"/> digits before or after the point; <c>true</c> or
    /// <c>false</c>. Missing, null, objects and arrays give null. Never throws, so one bad key can't stop a lookup.
    /// </summary>
    public static string? Text(JsonNode? value)
    {
        if (value is not JsonValue scalar)
        {
            return null;
        }

        return scalar.GetValueKind() switch
        {
            JsonValueKind.String => JsonText.Read(scalar, out var text) == JsonTextKind.Valid ? text : null,
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => Plain(scalar.ToJsonString()),
            _ => null,
        };
    }

    /// <summary>A JSON number's exact value in plain form, worked out from its text, so nothing is rounded: 42, 42.0 and 4.2e1 are all <c>42</c>.</summary>
    private static string? Plain(string json)
    {
        var match = JsonNumber().Match(json);
        if (!match.Success || !int.TryParse(match.Groups["exp"].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var exponent) && match.Groups["exp"].Success)
        {
            return null;
        }

        // value = digits × 10^scale, with digits free of leading and trailing zeros.
        var fraction = match.Groups["frac"].Value;
        var digits = (match.Groups["int"].Value + fraction).TrimStart('0');
        long scale = (long)exponent - fraction.Length;
        var trimmed = digits.TrimEnd('0');
        scale += digits.Length - trimmed.Length;
        digits = trimmed;
        if (digits.Length == 0)
        {
            return "0";
        }

        string plain;
        if (scale >= 0)
        {
            if (digits.Length + scale > MaxDigits)
            {
                return null;
            }

            plain = digits + new string('0', (int)scale);
        }
        else
        {
            var after = -scale;
            if (after > MaxDigits || digits.Length - after > MaxDigits)
            {
                return null;
            }

            plain = after >= digits.Length
                ? "0." + new string('0', (int)(after - digits.Length)) + digits
                : digits[..(int)(digits.Length - after)] + "." + digits[(int)(digits.Length - after)..];
        }

        return match.Groups["minus"].Success ? "-" + plain : plain;
    }

    [GeneratedRegex(@"^(?<minus>-)?(?<int>\d+)(?:\.(?<frac>\d+))?(?:[eE](?<exp>[+-]?\d+))?$")]
    private static partial Regex JsonNumber();
}
