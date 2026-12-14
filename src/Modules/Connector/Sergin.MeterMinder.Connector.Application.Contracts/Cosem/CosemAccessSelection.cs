using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Sergin.MeterMinder.Connector.Application.Contracts.Cosem;

/// <summary>
/// Builds and reads the DLMS selective access of a profile generic buffer (class 7, attribute 2): the access selector
/// and its parameters in GXDLMS XML.
/// </summary>
public static class CosemAccessSelection
{
    /// <summary>Access selector 1: a range of the clock column (capture time).</summary>
    public const byte Range = 1;

    /// <summary>Access selector 2: a range of entries.</summary>
    public const byte Entry = 2;

    public const int MaxRangeDays = 31;
    public const int MaxEntries = 1000;
    public const int DefaultLastRows = 96;

    private const int DateTimeLength = 12;

    // The restricting object of a range read: the clock (class 8, 0.0.1.0.0.255, attribute 2, data index 0).
    private const string ClockDescriptor = """
        <Structure Qty="04">
          <UInt16 Value="0008" />
          <OctetString Value="0000010000FF" />
          <Int8 Value="02" />
          <UInt16 Value="0000" />
        </Structure>
        """;

    /// <summary>The access selector and the parameters XML for <paramref name="selection"/>.</summary>
    public static (byte Selector, string ParametersXml) Build(CosemSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (selection.IsRange)
        {
            string from = CosemData.OctetString(CosemDateTime.UtcNow(selection.FromUtc!.Value).ToBytes());
            string to = CosemData.OctetString(CosemDateTime.UtcNow(selection.ToUtc!.Value).ToBytes());
            return (Range, $"""
                <Structure Qty="04">
                {ClockDescriptor}
                {from}
                {to}
                <Array Qty="00" />
                </Structure>
                """);
        }

        return (Entry, $"""
            <Structure Qty="04">
            {UInt32(selection.FromEntry!.Value)}
            {UInt32(selection.ToEntry!.Value)}
            <UInt16 Value="0001" />
            <UInt16 Value="0000" />
            </Structure>
            """);
    }

    /// <summary>The inverse of <see cref="Build"/>. Null for no selector or for XML it cannot read; it never throws.</summary>
    public static CosemSelection? Read(byte? selector, string? parametersXml)
    {
        if (selector is null || string.IsNullOrWhiteSpace(parametersXml))
        {
            return null;
        }

        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var stringReader = new StringReader(parametersXml);
            using var reader = XmlReader.Create(stringReader, settings);
            var root = XElement.Load(reader);
            List<string> values = root.Name.LocalName == "Structure" && root.Elements().Count() == 4
                ? [.. root.Elements().Select(e => e.Attribute("Value")?.Value ?? string.Empty)]
                : [];
            if (values.Count != 4)
            {
                return null;
            }

            return selector switch
            {
                Range => ReadRange(values[1], values[2]),
                Entry => ReadEntry(values[0], values[1]),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is XmlException or FormatException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>The <c>AccessSelection</c> element of a Get request.</summary>
    public static string ToXml(byte selector, string parametersXml)
    {
        ArgumentNullException.ThrowIfNull(parametersXml);
        return $"""
            <AccessSelection>
              <AccessSelector Value="{selector.ToString("X2", CultureInfo.InvariantCulture)}" />
              <AccessParameters>
            {parametersXml}
              </AccessParameters>
            </AccessSelection>
            """;
    }

    private static string UInt32(uint value)
        => string.Create(CultureInfo.InvariantCulture, $"""<UInt32 Value="{value:X8}" />""");

    private static CosemSelection? ReadRange(string fromHex, string toHex)
    {
        DateTime? from = ReadUtc(fromHex);
        DateTime? to = ReadUtc(toHex);
        return from is { } f && to is { } t ? CosemSelection.ByRange(f, t) : null;
    }

    private static DateTime? ReadUtc(string hex)
    {
        byte[] bytes = Convert.FromHexString(hex);
        if (bytes.Length != DateTimeLength)
        {
            return null;
        }

        ErrorOr<CosemDateTime> value = CosemDateTime.FromBytes(bytes);
        return value.IsError ? null : value.Value.ToUtc();
    }

    private static CosemSelection? ReadEntry(string fromHex, string toHex)
    {
        uint from = uint.Parse(fromHex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        uint to = uint.Parse(toHex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        return CosemSelection.ByEntry(from, to);
    }
}
