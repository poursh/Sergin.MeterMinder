using System.Globalization;
using System.Xml.Linq;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>What a profile's rows hold, as its <c>capture_objects</c> and <c>capture_period</c> say.</summary>
/// <param name="ClockColumns">One entry per column: true for the clock's time.</param>
/// <param name="CapturePeriodSeconds">Seconds between two rows; 0 when rows are not captured by time; null when it was not read.</param>
public sealed record CosemProfileLayout(IReadOnlyList<bool> ClockColumns, uint? CapturePeriodSeconds)
{
    private const uint ClockClass = 8;
    private const uint ClockTime = 2;

    /// <summary>The layout from the two attributes as the meter answered them; null when <c>capture_objects</c> was not read or does not read.</summary>
    public static CosemProfileLayout? Read(string? captureObjectsXml, string? capturePeriodXml)
    {
        if (captureObjectsXml is null || CosemData.ParseSingle(captureObjectsXml) is not { IsError: false, Value: { Name.LocalName: "Array" } objects })
        {
            return null;
        }

        List<bool> clocks = [];
        foreach (XElement captured in objects.Elements())
        {
            // class_id, logical_name, attribute_index, data_index.
            XElement[] parts = [.. captured.Elements()];
            if (parts.Length != 4 || Number(parts[0]) is not { } classId || Number(parts[2]) is not { } attribute)
            {
                return null;
            }

            clocks.Add(classId == ClockClass && attribute == ClockTime);
        }

        return clocks.Count == 0 ? null : new CosemProfileLayout(clocks, Period(capturePeriodXml));
    }

    private static uint? Period(string? xml)
        => xml is not null && CosemData.ParseSingle(xml) is { IsError: false, Value: { Name.LocalName: "UInt32" } period } ? Number(period) : null;

    // GXDLMS writes an integer in hexadecimal, at its full width.
    private static uint? Number(XElement item)
    {
        int digits = item.Name.LocalName switch
        {
            "Int8" or "UInt8" => 2,
            "Int16" or "UInt16" => 4,
            "UInt32" => 8,
            _ => 0,
        };

        return item.Attribute("Value")?.Value is { } value && value.Length == digits
            && uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint number)
                ? number
                : null;
    }
}

/// <summary>
/// A profile's buffer with the cells filled in that the meter left out. A meter may send <c>None</c> for a cell that follows from the
/// row before (Blue Book, Profile generic): the clock's time is then one capture period later, and any other value is the same.
/// </summary>
/// <param name="Buffer">The rows. A cell that cannot be worked out is still <c>None</c>.</param>
/// <param name="Filled">How many cells were filled in.</param>
/// <param name="TimesWithoutLayout">How many times stay out only because the layout or its period is not known.</param>
public sealed record CosemProfileRows(XElement Buffer, int Filled, int TimesWithoutLayout)
{
    private const string None = "None";

    /// <param name="buffer">What the meter answered. It is not changed. Anything but a list of rows is given back as it is.</param>
    /// <param name="layout">
    /// Null when it is not known. A time is then not filled in: it could be the clock's, which advances, or a captured one, such as the
    /// time of a maximum, which repeats. A layout with another number of columns than the rows is not used.
    /// </param>
    public static CosemProfileRows Rebuild(XElement buffer, CosemProfileLayout? layout)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        if (buffer.Name.LocalName != "Array" || buffer.Elements().Any(row => row.Name.LocalName != "Structure"))
        {
            return new CosemProfileRows(buffer, 0, 0);
        }

        var rebuilt = new XElement(buffer);
        int columns = rebuilt.Elements().Select(row => row.Elements().Count()).DefaultIfEmpty().Max();
        CosemProfileLayout? fitting = layout?.ClockColumns.Count == columns ? layout : null;
        var before = new XElement?[columns];
        int filled = 0;
        int times = 0;

        foreach (XElement row in rebuilt.Elements())
        {
            XElement[] cells = [.. row.Elements()];
            for (int column = 0; column < cells.Length; column++)
            {
                if (cells[column].Name.LocalName != None)
                {
                    before[column] = cells[column];
                    continue;
                }

                if (IsUnknownTime(before[column], column, fitting))
                {
                    // Every time after it stays out too, until the meter sends one.
                    times++;
                    continue;
                }

                before[column] = Next(before[column], fitting?.ClockColumns[column] == true, fitting?.CapturePeriodSeconds ?? 0);
                if (before[column] is { } next)
                {
                    cells[column].ReplaceWith(next);
                    filled++;
                }
            }
        }

        return new CosemProfileRows(rebuilt, filled, times);
    }

    private static bool IsUnknownTime(XElement? before, int column, CosemProfileLayout? layout)
        => before is not null && Time(before) is not null
            && (layout is null || layout.ClockColumns[column] && layout.CapturePeriodSeconds is null);

    private static XElement? Next(XElement? before, bool isClock, uint periodSeconds)
    {
        if (before is null)
        {
            return null;
        }

        if (!isClock)
        {
            return new XElement(before);
        }

        if (periodSeconds == 0 || Time(before) is not { } time || time.DateTime > DateTime.MaxValue.AddSeconds(-(double)periodSeconds))
        {
            return null;
        }

        return new XElement(before.Name, new XAttribute("Value", Convert.ToHexString((time with { DateTime = time.DateTime.AddSeconds(periodSeconds) }).ToBytes())));
    }

    private static CosemDateTime? Time(XElement cell)
    {
        if (cell.Name.LocalName != "OctetString" || cell.Attribute("Value")?.Value is not { Length: 24 } hex || !hex.All(char.IsAsciiHexDigit))
        {
            return null;
        }

        ErrorOr<CosemDateTime> read = CosemDateTime.FromBytes(Convert.FromHexString(hex));

        return read.IsError ? null : read.Value;
    }
}
