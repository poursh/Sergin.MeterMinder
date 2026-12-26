using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards;

/// <summary>
/// The code a device standard is known and stored by, such as <c>generic</c> or <c>fid2</c>: lower-case words and digits joined
/// by dashes. A code says nothing about whether its standard is loaded. Equal by value.
/// </summary>
[JsonConverter(typeof(DeviceStandardCodeJsonConverter))]
public sealed partial record DeviceStandardCode : IValueObject<string>
{
    /// <exception cref="ArgumentException">The value is not a well-formed code.</exception>
    public DeviceStandardCode(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (!WellFormed().IsMatch(value))
        {
            throw new ArgumentException($"'{value}' is not a device standard code: lower-case letters and digits, in words joined by dashes.", nameof(value));
        }

        Value = value;
    }

    /// <summary>The standard of a model that chose none.</summary>
    public static DeviceStandardCode Generic { get; } = new("generic");

    public static DeviceStandardCode Fid2 { get; } = new("fid2");

    public static DeviceStandardCode GoldcardDcu { get; } = new("goldcard-dcu");

    public string Value { get; }

    public override string ToString() => Value;

    [GeneratedRegex(@"\A[a-z0-9]+(-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex WellFormed();
}

/// <summary>A code as its plain text.</summary>
internal sealed class DeviceStandardCodeJsonConverter : JsonConverter<DeviceStandardCode>
{
    public override DeviceStandardCode? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string? text = reader.GetString();

        try
        {
            return text is null ? null : new DeviceStandardCode(text);
        }
        catch (ArgumentException ex)
        {
            throw new JsonException(ex.Message, ex);
        }
    }

    public override void Write(Utf8JsonWriter writer, DeviceStandardCode value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);

        writer.WriteStringValue(value.Value);
    }
}
