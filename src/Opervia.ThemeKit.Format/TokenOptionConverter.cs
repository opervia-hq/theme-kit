using System.Text.Json;
using System.Text.Json.Serialization;

namespace Opervia.ThemeKit.Format;

/// <summary>Reads a token option written as a string or as an object (spec "Fonts").</summary>
internal sealed class TokenOptionConverter : JsonConverter<TokenOption>
{
    public override bool HandleNull => true;

    public override TokenOption Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return new TokenOption { Name = reader.GetString() };
            case JsonTokenType.StartObject:
                var written = JsonSerializer.Deserialize<WrittenOption>(ref reader, options)!;
                return new TokenOption { Name = written.Name, Fallback = written.Fallback, Files = written.Files, IsObject = true };
            default:
                throw new JsonException("Each option must be a string or an object with a \"name\".");
        }
    }

    public override void Write(Utf8JsonWriter writer, TokenOption value, JsonSerializerOptions options)
    {
        if (!value.IsObject)
        {
            writer.WriteStringValue(value.Name);
            return;
        }

        JsonSerializer.Serialize(writer, new WrittenOption(value.Name, value.Fallback, value.Files), options);
    }

    /// <summary>The object form, read with the same strict options (no duplicate properties, nulls only where allowed).</summary>
    private sealed record WrittenOption(string? Name, string? Fallback, IReadOnlyList<FontFile>? Files);
}
