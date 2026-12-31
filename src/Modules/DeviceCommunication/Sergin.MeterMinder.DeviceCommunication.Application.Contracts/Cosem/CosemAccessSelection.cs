using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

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

    /// <summary>Access selector 3: a range of one meter's rows, in a gateway that stores them for its meters.</summary>
    public const byte Meter = 3;

    public const int MaxMeterNumberLength = 32;
    public const int MaxRangeDays = 31;
    public const int MaxEntries = 1000;
    public const int DefaultLastRows = 96;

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
            return (Range, RangeXml(CosemDateTime.UtcNow(selection.FromUtc!.Value), CosemDateTime.UtcNow(selection.ToUtc!.Value)));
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

    /// <summary>
    /// A range built by <see cref="Build(CosemSelection)"/>, with its limits as the meter's own local time in
    /// <paramref name="zone"/>. Anything else comes back as given.
    /// </summary>
    public static string InZone(byte selector, string parametersXml, TimeZoneInfo zone)
        => Read(selector, parametersXml) is { IsRange: true } range
            ? RangeXml(CosemDateTime.LocalAt(range.FromUtc!.Value, zone), CosemDateTime.LocalAt(range.ToUtc!.Value, zone))
            : parametersXml;

    /// <summary>True when the selection may be sent: a meter number of printable ASCII, and a range within <see cref="MaxRangeDays"/>, oldest first.</summary>
    public static bool IsValid(CosemMeterSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);

        return !string.IsNullOrWhiteSpace(selection.MeterNumber)
            && selection.MeterNumber.Length <= MaxMeterNumberLength
            && selection.MeterNumber.All(character => character is >= ' ' and <= '~')
            && selection.From < selection.To
            && selection.To - selection.From <= TimeSpan.FromDays(MaxRangeDays);
    }

    /// <summary>The access selector and the parameters XML for <paramref name="selection"/>: the meter and the time to read from, then to.</summary>
    public static (byte Selector, string ParametersXml) Build(CosemMeterSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return (Meter, $"""
            <Structure Qty="04">
            {VisibleString(selection.MeterNumber)}
            {GatewayTime(selection.From)}
            {VisibleString(selection.MeterNumber)}
            {GatewayTime(selection.To)}
            </Structure>
            """);
    }

    /// <summary>The inverse of <see cref="Build(CosemSelection)"/>. Null for no selector or for XML it cannot read; it never throws.</summary>
    public static CosemSelection? Read(byte? selector, string? parametersXml)
    {
        return Values(parametersXml) is { } values ? Read(selector, values) : null;
    }

    /// <summary>The inverse of <see cref="Build(CosemMeterSelection)"/>. Null for another selector or for XML it cannot read; it never throws.</summary>
    public static CosemMeterSelection? ReadMeter(byte? selector, string? parametersXml)
    {
        if (selector != Meter || Values(parametersXml) is not [{ } meter, { } from, _, { } to] || string.IsNullOrEmpty(meter))
        {
            return null;
        }

        return ReadTime(from) is { } first && ReadTime(to) is { } last
            ? new CosemMeterSelection(meter, first.DateTime, last.DateTime)
            : null;
    }

    private static CosemSelection? Read(byte? selector, List<string> values)
    {
        try
        {
            return selector switch
            {
                Range => ReadRange(values[1], values[2]),
                Entry => ReadEntry(values[0], values[1]),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            return null;
        }
    }

    // The values of the four parts of a selection's structure; null for anything else.
    private static List<string>? Values(string? parametersXml)
    {
        if (string.IsNullOrWhiteSpace(parametersXml))
        {
            return null;
        }

        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var stringReader = new StringReader(parametersXml);
            using var reader = XmlReader.Create(stringReader, settings);
            var root = XElement.Load(reader);

            return root.Name.LocalName == "Structure" && root.Elements().Count() == 4
                ? [.. root.Elements().Select(e => e.Attribute("Value")?.Value ?? string.Empty)]
                : null;
        }
        catch (Exception ex) when (ex is XmlException or ArgumentException)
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

    private static string RangeXml(CosemDateTime from, CosemDateTime to) => $"""
        <Structure Qty="04">
        {ClockDescriptor}
        {CosemData.OctetString(from.ToBytes())}
        {CosemData.OctetString(to.ToBytes())}
        <Array Qty="00" />
        </Structure>
        """;

    private static string UInt32(uint value)
        => string.Create(CultureInfo.InvariantCulture, $"""<UInt32 Value="{value:X8}" />""");

    private static string VisibleString(string text) => new XElement("String", new XAttribute("Value", text)).ToString();

    private static string GatewayTime(DateTime time) => CosemData.OctetString(new CosemDateTime(time, DeviationMinutes: null, ClockStatus: 0xFF).ToBytes());

    private static CosemSelection? ReadRange(string fromHex, string toHex)
    {
        DateTime? from = ReadUtc(fromHex);
        DateTime? to = ReadUtc(toHex);
        return from is { } f && to is { } t ? CosemSelection.ByRange(f, t) : null;
    }

    private static DateTime? ReadUtc(string hex) => ReadTime(hex)?.ToUtc();

    private static CosemDateTime? ReadTime(string hex)
    {
        try
        {
            ErrorOr<CosemDateTime> value = CosemDateTime.FromBytes(Convert.FromHexString(hex));
            return value.IsError ? null : value.Value;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static CosemSelection? ReadEntry(string fromHex, string toHex)
    {
        uint from = uint.Parse(fromHex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        uint to = uint.Parse(toHex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        return CosemSelection.ByEntry(from, to);
    }
}
