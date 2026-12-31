using System.Globalization;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>Turns text a person typed into the data element for a COSEM attribute of a given data type.</summary>
public static class CosemTypedValue
{
    private static readonly string[] supported =
        ["boolean", "integer", "long", "double-long", "unsigned", "long-unsigned", "double-long-unsigned", "enum"];

    /// <summary>True when <see cref="ToXml"/> can build a value of <paramref name="dataType"/>.</summary>
    public static bool IsSupported(string dataType) => Array.IndexOf(supported, dataType) >= 0;

    /// <summary>
    /// The data element for <paramref name="text"/> as COSEM <paramref name="dataType"/> (invariant culture), in the form
    /// <see cref="CosemData"/> builds: the value as upper-case two's-complement hex of the type's width.
    /// </summary>
    public static ErrorOr<string> ToXml(string dataType, string text)
    {
        ArgumentNullException.ThrowIfNull(dataType);
        text = text?.Trim() ?? string.Empty;

        return dataType switch
        {
            "boolean" => Boolean(text),
            "integer" => Signed(dataType, "Int8", text, sbyte.MinValue, sbyte.MaxValue, 2),
            "long" => Signed(dataType, "Int16", text, short.MinValue, short.MaxValue, 4),
            "double-long" => Signed(dataType, "Int32", text, int.MinValue, int.MaxValue, 8),
            "unsigned" => Unsigned(dataType, "UInt8", text, byte.MaxValue, 2),
            "long-unsigned" => Unsigned(dataType, "UInt16", text, ushort.MaxValue, 4),
            "double-long-unsigned" => Unsigned(dataType, "UInt32", text, uint.MaxValue, 8),
            "enum" => Unsigned(dataType, "Enum", text, byte.MaxValue, 2),
            _ => Error.Validation("Cosem.Value.Unsupported", $"A value of type '{dataType}' cannot be entered."),
        };
    }

    private static ErrorOr<string> Boolean(string text)
    {
        if (!bool.TryParse(text, out bool value))
        {
            return Format("boolean");
        }

        string hex = value ? "01" : "00";
        return $"""<Boolean Value="{hex}" />""";
    }

    private static ErrorOr<string> Signed(string dataType, string element, string text, long min, long max, int digits)
    {
        if (!long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value) || value < min || value > max)
        {
            return Format(dataType);
        }

        // Two's complement of the type's width: mask the 64-bit value down to the width's hex digits.
        string hex = value.ToString("X16", CultureInfo.InvariantCulture)[^digits..];
        return $"""<{element} Value="{hex}" />""";
    }

    private static ErrorOr<string> Unsigned(string dataType, string element, string text, ulong max, int digits)
    {
        if (!ulong.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out ulong value) || value > max)
        {
            return Format(dataType);
        }

        string hex = value.ToString("X16", CultureInfo.InvariantCulture)[^digits..];
        return $"""<{element} Value="{hex}" />""";
    }

    private static Error Format(string dataType)
        => Error.Validation("Cosem.Value.Format", $"Enter a {dataType} value.");
}
