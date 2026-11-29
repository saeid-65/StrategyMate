using System.Text.Json;
using System.Text.Json.Serialization;

namespace StrategyMate.Helpers;

/// <summary>
/// JSON converter for nullable long that accepts:
///   - integers (e.g. 2897)
///   - floating-point numbers (e.g. 2897.0, rounds to nearest)
///   - strings (e.g. "2897")
///   - null
/// Useful for APIs (like TSETMC) that occasionally emit mixed types.
/// </summary>
public class NullableLongConverter : JsonConverter<long?>
{
    public override long? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return null;

            case JsonTokenType.Number:
                if (reader.TryGetInt64(out var l))
                    return l;
                if (reader.TryGetDouble(out var d))
                    return (long)Math.Round(d);
                throw new JsonException($"Cannot convert number to long: {reader.GetDouble()}");

            case JsonTokenType.String:
                var s = reader.GetString();
                if (string.IsNullOrWhiteSpace(s))
                    return null;
                if (long.TryParse(s, out var ls))
                    return ls;
                if (double.TryParse(s, System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out var ds))
                    return (long)Math.Round(ds);
                throw new JsonException($"Cannot parse string as long: '{s}'");

            default:
                throw new JsonException($"Unexpected token {reader.TokenType} for long?");
        }
    }

    public override void Write(Utf8JsonWriter writer, long? value, JsonSerializerOptions options)
    {
        if (value is null)
            writer.WriteNullValue();
        else
            writer.WriteNumberValue(value.Value);
    }
}