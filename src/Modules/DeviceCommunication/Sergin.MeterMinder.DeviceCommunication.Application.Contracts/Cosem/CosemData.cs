using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>What a meter answered: <see cref="ResultCode"/> is null on success, else the access or action result name.</summary>
/// <param name="ResultCode">For example <c>ReadWriteDenied</c>. Null on success.</param>
/// <param name="Data">The data element (<c>OctetString</c>, <c>UInt32</c>, ...), when the answer carries one.</param>
public sealed record CosemValue(string? ResultCode, XElement? Data);

/// <summary>Builds and reads GXDLMS XML data elements, the form Sergin.Dlms sends and returns.</summary>
public static class CosemData
{
    /// <summary>
    /// The value a request stores to set a clock to the HES's time: the Connector replaces it with its own UTC time, as a
    /// COSEM date-time, when it sends the request.
    /// </summary>
    public const string HesTimeNowMarker = "hes-time-now";

    private const string Success = "Success";

    private static readonly HashSet<string> elementNames = new(StringComparer.Ordinal)
    {
        "None", "Array", "Structure", "Boolean", "BitString", "OctetString", "String", "StringUTF8", "Enum", "Int8",
        "Int16", "Int32", "Int64", "UInt8", "UInt16", "UInt32", "UInt64", "Float32", "Float64", "DateTime",
    };

    public static string OctetString(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return $"""<OctetString Value="{Convert.ToHexString(value)}" />""";
    }

    /// <summary>A COSEM <c>integer</c> (signed 8 bits). GXDLMS, and so Sergin.Dlms and the meters' translator, name it <c>Int8</c>.</summary>
#pragma warning disable CA1720 // named after the COSEM type integer
    public static string Integer(sbyte value)
        => string.Create(CultureInfo.InvariantCulture, $"""<Int8 Value="{(byte)value:X2}" />""");
#pragma warning restore CA1720

    /// <summary>Parses exactly one data element. Empty input, a second root and an unknown element name are refused.</summary>
    public static ErrorOr<XElement> ParseSingle(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return Error.Validation("Cosem.Xml.Empty", "The value is empty.");
        }

        ErrorOr<XElement> parsed = Parse(xml, "The value is not one XML element.");
        if (parsed.IsError)
        {
            return parsed;
        }

        XElement root = parsed.Value;
        return elementNames.Contains(root.Name.LocalName)
            ? root
            : Error.Validation("Cosem.Xml.UnknownElement", $"'{root.Name.LocalName}' is not a COSEM data element.");
    }

    /// <summary>
    /// The text of an <c>OctetString</c>, whose <paramref name="value"/> is ASCII in hex, or of a visible <c>String</c>, whose value is
    /// the text itself (a firmware identifier, a serial number); a validation error for any other element or for hex that is not.
    /// </summary>
    public static ErrorOr<string> AsciiText(string elementName, string value)
    {
        if (elementName == "String")
        {
            return value;
        }

        if (elementName != "OctetString")
        {
            return Error.Validation("Cosem.Xml.NotText", $"A {elementName} is not a text.");
        }

        try
        {
            return Encoding.ASCII.GetString(Convert.FromHexString(value));
        }
        catch (FormatException)
        {
            return Error.Validation("Cosem.Xml.NotHex", "The text is not hexadecimal.");
        }
    }

    /// <summary>Reads a Get, Set or Action response: its result name (null on success) and the data it carries.</summary>
    public static ErrorOr<CosemValue> Read(string responseXml)
    {
        if (string.IsNullOrWhiteSpace(responseXml))
        {
            return Error.Validation("Cosem.Xml.Empty", "The response is empty.");
        }

        ErrorOr<XElement> parsed = Parse(responseXml, "The response is not XML.");
        if (parsed.IsError)
        {
            return parsed.Errors;
        }

        XElement root = parsed.Value;
        XElement? data = root.Descendants("Data").FirstOrDefault()?.Elements().FirstOrDefault();
        string? error = root.Descendants("DataAccessError").FirstOrDefault()?.Attribute("Value")?.Value;
        if (error is not null)
        {
            return new CosemValue(error, null);
        }

        string? result = root.Descendants("Result").Select(r => r.Attribute("Value")?.Value).FirstOrDefault(v => v is not null);
        if (result is not null)
        {
            return new CosemValue(result == Success ? null : result, data);
        }

        return data is not null
            ? new CosemValue(null, data)
            : Error.Validation("Cosem.Xml.NoResult", "The response carries neither data nor a result.");
    }

    /// <summary>The one place user XML is parsed: no DTD, no external resolver.</summary>
    internal static ErrorOr<XElement> Parse(string xml, string message)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        try
        {
            using var stringReader = new StringReader(xml);
            using var reader = XmlReader.Create(stringReader, settings);
            return XElement.Load(reader);
        }
        catch (XmlException)
        {
            return Error.Validation("Cosem.Xml.Invalid", message);
        }
    }
}
