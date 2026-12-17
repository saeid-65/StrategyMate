using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StrategyMate.Helpers;

/// <summary>
/// JSON converter for <see cref="long"/> that accepts:
///   - integers (e.g. 123456)
///   - floating-point numbers (e.g. 123456.0, rounded)
///   - strings (e.g. "123456")
///
/// TSETMC occasionally emits numbers as strings or decimals in
/// different endpoints, so we use this converter for all numeric
/// fields coming from the API.
/// </summary>
public class FlexibleLongConverter : JsonConverter<long>
{
    public override long Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                if (reader.TryGetInt64(out var l))
                    return l;
                if (reader.TryGetDouble(out var d))
                    return (long)Math.Round(d);
                throw new JsonException($"Cannot convert number to long: {reader.GetDouble()}");

            case JsonTokenType.String:
                var s = reader.GetString();
                if (string.IsNullOrWhiteSpace(s))
                    return 0;
                if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ls))
                    return ls;
                if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var ds))
                    return (long)Math.Round(ds);
                throw new JsonException($"Cannot parse string as long: '{s}'");

            case JsonTokenType.Null:
                return 0;

            default:
                throw new JsonException($"Unexpected token {reader.TokenType} for long");
        }
    }

    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value);
    }
}