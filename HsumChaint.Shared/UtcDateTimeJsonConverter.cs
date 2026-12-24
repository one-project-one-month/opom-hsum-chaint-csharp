using System.Text.Json;
using System.Text.Json.Serialization;

namespace HsumChaint.Shared;

/// <summary>Serializes UTC-instant <see cref="DateTime"/> values with a UTC marker, treating unspecified kinds as UTC.</summary>
public sealed class UtcDateTimeJsonConverter : JsonConverter<DateTime>
{
    /// <summary>Reads a date-time value without changing existing request parsing behavior.</summary>
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.GetDateTime();
    }

    /// <summary>Writes a date-time value marked as UTC.</summary>
    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        var utcValue = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

        writer.WriteStringValue(utcValue);
    }
}

/// <summary>Serializes nullable UTC-instant <see cref="DateTime"/> values with a UTC marker when present.</summary>
public sealed class UtcNullableDateTimeJsonConverter : JsonConverter<DateTime?>
{
    private static readonly UtcDateTimeJsonConverter InnerConverter = new();

    /// <summary>Reads a nullable date-time value without changing existing request parsing behavior.</summary>
    public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.Null ? null : reader.GetDateTime();
    }

    /// <summary>Writes a nullable date-time value marked as UTC when present.</summary>
    public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        InnerConverter.Write(writer, value.Value, options);
    }
}
