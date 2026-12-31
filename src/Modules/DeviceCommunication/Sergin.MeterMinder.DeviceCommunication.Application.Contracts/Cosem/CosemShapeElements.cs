using System.Globalization;
using System.Xml.Linq;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>The data elements of the COSEM data types, as Sergin.Dlms names them.</summary>
internal static class CosemShapeElements
{
    public const string OctetString = "OctetString";

    /// <summary>In place of a secret. No device sends it, and no request may carry it.</summary>
    public const string Hidden = "Hidden";

    private static readonly Dictionary<string, string> byType = new(StringComparer.Ordinal)
    {
        ["boolean"] = "Boolean",
        ["integer"] = "Int8",
        ["long"] = "Int16",
        ["double-long"] = "Int32",
        ["long64"] = "Int64",
        ["unsigned"] = "UInt8",
        ["long-unsigned"] = "UInt16",
        ["double-long-unsigned"] = "UInt32",
        ["long64-unsigned"] = "UInt64",
        ["enum"] = "Enum",
        ["float32"] = "Float32",
        ["float64"] = "Float64",
        ["octet-string"] = OctetString,
        ["visible-string"] = "String",
        ["utf8-string"] = "StringUTF8",
    };

    public static string? ElementOf(string dataType) => byType.GetValueOrDefault(dataType);

    public static bool IsText(string dataType) => dataType is "octet-string" or "visible-string" or "utf8-string";

    public static XElement Scalar(string name, string value) => new(name, new XAttribute("Value", value));

    public static string? ValueOf(XElement element) => element.Attribute("Value")?.Value;

    /// <summary>The number of an integer or enum element; null for any other element, and for a number over <see cref="long.MaxValue"/>.</summary>
    public static long? Number(XElement element)
    {
        string name = element.Name.LocalName;
        if (!ulong.TryParse(ValueOf(element), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong bits))
        {
            return null;
        }

        return name switch
        {
            "Int8" when bits <= byte.MaxValue => (sbyte)bits,
            "Int16" when bits <= ushort.MaxValue => (short)bits,
            "Int32" when bits <= uint.MaxValue => (int)bits,
            "Int64" => (long)bits,
            "Enum" or "UInt8" or "UInt16" or "UInt32" or "UInt64" when bits <= long.MaxValue => (long)bits,
            _ => null,
        };
    }

    /// <summary>True for an element that carries nothing: null-data, an empty array or an empty octet string.</summary>
    public static bool IsEmpty(XElement element) => element.Name.LocalName switch
    {
        "None" => true,
        "Array" => !element.HasElements,
        OctetString => string.IsNullOrEmpty(ValueOf(element)),
        _ => false,
    };
}
