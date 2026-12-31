using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>A list of rows a value shows as a table.</summary>
public sealed record CosemValueTable(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>A value the way the page shows it: a text, a table when the value is a list of structures, and the XML as stored.</summary>
/// <param name="Note">What the reader must know of the table: cells the meter left out of a profile's rows, filled in or not.</param>
public sealed record CosemValueView(string Text, CosemValueTable? Table, string RawXml, string? Note = null)
{
    /// <summary>True when the value needs a block of its own, not a line.</summary>
    public bool Large => Table is not null || Text.Length > 40;
}

/// <summary>
/// Shows the data element the meter answered with by the data type it holds: integers in decimal, octet strings as a clock,
/// a logical name, text or hex, a scaler and unit with the unit's name, and a list of structures as a table.
/// </summary>
internal static class CosemValueFormatter
{
    private const ushort RegisterClass = 3;
    private const ushort ClockClass = 8;
    private const ushort AssociationClass = 15;
    private const ushort ProfileClass = 7;
    private const ushort DisconnectClass = 70;
    private const int LogicalNameLength = 6;
    private const string HiddenXml = "<Hidden />";

    /// <param name="shape">What the answer is made of, when the device's standard says so: a table under its names, or one text.</param>
    /// <param name="names">The texts the shape names.</param>
    /// <param name="layout">For a profile's buffer: what its rows hold, when the meter was asked. See <see cref="CosemProfileRows"/>.</param>
    public static CosemValueView Format(
        ushort classId, byte index, string resultXml, IStringLocalizer localizer, CosemShape? shape = null, CosemNames? names = null, CosemProfileLayout? layout = null)
    {
        ArgumentNullException.ThrowIfNull(resultXml);
        ArgumentNullException.ThrowIfNull(localizer);

        if (shape is not null && Shaped(shape, resultXml, localizer, names ?? CosemNames.BuiltIn) is { } shaped)
        {
            return shaped;
        }

        ErrorOr<XElement> parsed = CosemData.ParseSingle(resultXml);
        if (parsed.IsError)
        {
            // The placeholder of a secret is not a COSEM element.
            return new CosemValueView(
                resultXml.Trim() == HiddenXml ? localizer.Text(CosemUiTexts.Hidden) : resultXml, null, resultXml);
        }

        XElement data = parsed.Value;
        string? curated = Curated(classId, index, resultXml, localizer);
        if (curated is not null)
        {
            return new CosemValueView(curated, null, resultXml);
        }

        if (IsScalerUnit(classId, index) && ScalerUnit(data, localizer) is { } scalerUnit)
        {
            return new CosemValueView(scalerUnit, null, resultXml);
        }

        CosemProfileRows? rows = IsBuffer(classId, index) ? CosemProfileRows.Rebuild(data, layout) : null;
        if (Table(classId, index, rows?.Buffer ?? data, localizer) is { } table)
        {
            return new CosemValueView(
                localizer.Text(CosemUiTexts.RowCount, new { table.Rows.Count }), table, resultXml, rows is null ? null : LeftOut(rows, localizer));
        }

        return new CosemValueView(Cell(data, index == 1, localizer), null, resultXml);
    }

    /// <summary>The value of a <c>UInt32</c> element (such as a profile's entries_in_use), or null for anything else.</summary>
    public static uint? UInt32(string resultXml)
    {
        ErrorOr<XElement> parsed = CosemData.ParseSingle(resultXml);

        return !parsed.IsError && parsed.Value.Name.LocalName == "UInt32" && Integer(parsed.Value) is { } value ? (uint)value : null;
    }

    /// <summary>The value of an <c>Enum</c> element (such as the disconnect control's control_state), or null for anything else.</summary>
    public static byte? Enum(string resultXml)
    {
        ErrorOr<XElement> parsed = CosemData.ParseSingle(resultXml);

        return !parsed.IsError && parsed.Value.Name.LocalName == "Enum" && Integer(parsed.Value) is { } value ? (byte)value : null;
    }

    /// <summary>The register's value with its scaler applied and its unit, for example <c>12483.902 Wh</c>, or null when either does not read.</summary>
    public static string? Scaled(string valueXml, string scalerUnitXml, IStringLocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(valueXml);
        ArgumentNullException.ThrowIfNull(scalerUnitXml);
        ArgumentNullException.ThrowIfNull(localizer);

        ErrorOr<XElement> value = CosemData.ParseSingle(valueXml);
        ErrorOr<XElement> scalerUnit = CosemData.ParseSingle(scalerUnitXml);
        if (value.IsError || scalerUnit.IsError || Integer(value.Value) is not { } number)
        {
            return null;
        }

        if (ScalerAndUnit(scalerUnit.Value) is not { } pair)
        {
            return null;
        }

        // A decimal holds 28 digits: a larger scaler cannot be applied, so the value is left unscaled.
        if (Math.Abs(pair.Scaler) > 28)
        {
            return null;
        }

        decimal scaled = number;
        try
        {
            for (int i = 0; i < Math.Abs(pair.Scaler); i++)
            {
                scaled = pair.Scaler < 0 ? scaled / 10 : scaled * 10;
            }
        }
        catch (OverflowException)
        {
            return null;
        }

        string text = scaled.ToString(CultureInfo.InvariantCulture);
        string unit = CosemUnits.Name(pair.Unit);

        return pair.Unit == 255 ? text : text + " " + unit;
    }

    // Null when the answer is not of the shape. One with a secret somewhere in it is then not shown at all.
    private static CosemValueView? Shaped(CosemShape shape, string resultXml, IStringLocalizer localizer, CosemNames names)
    {
        ErrorOr<string> hidden = CosemShapeSecrets.Hide(shape, resultXml);
        ErrorOr<CosemShapeTable> read = hidden.IsError ? hidden.Errors : CosemShapeReader.ToTable(shape, hidden.Value);
        if (read.IsError)
        {
            return CosemShapeSecrets.Has(shape) ? new CosemValueView(localizer.Text(CosemUiTexts.Hidden), null, string.Empty) : null;
        }

        List<IReadOnlyList<string>> rows = [.. read.Value.Rows.Select(row => (IReadOnlyList<string>)[.. row.Select(Shown)])];
        if (shape is CosemScalar && rows is [[{ } only]])
        {
            return new CosemValueView(only, null, hidden.Value);
        }

        int unnamed = read.Value.HeaderKeys.Count(key => key == CosemShapeTextKeys.ValueColumn);
        int number = 0;
        string[] headers =
        [
            .. read.Value.HeaderKeys.Select(key => key == CosemShapeTextKeys.ValueColumn && unnamed > 1
                ? localizer.Text(CosemUiTexts.ValueColumnNumbered, new { Number = ++number })
                : TextOf(key)),
        ];

        return new CosemValueView(localizer.Text(CosemUiTexts.RowCount, new { rows.Count }), new CosemValueTable(headers, rows), hidden.Value);

        string TextOf(string key) => names.Text(key) is { } text ? localizer.Text(text) : key;

        string Shown(CosemCell cell) => cell switch
        {
            { Hidden: true } => localizer.Text(CosemUiTexts.Hidden),
            { TextKey: { } key } => TextOf(key),
            _ => cell.Text ?? string.Empty,
        };
    }

    private static bool IsBuffer(ushort classId, byte index) => classId == ProfileClass && index == 2;

    private static string? LeftOut(CosemProfileRows rows, IStringLocalizer localizer)
    {
        List<string> notes = [];
        if (rows.Filled > 0)
        {
            notes.Add(localizer.Text(CosemUiTexts.CellsFilled, new { Count = rows.Filled }));
        }

        if (rows.TimesWithoutLayout > 0)
        {
            notes.Add(localizer.Text(CosemUiTexts.TimesNotSent, new { Count = rows.TimesWithoutLayout }));
        }

        return notes.Count > 0 ? string.Join(' ', notes) : null;
    }

    private static string? Curated(ushort classId, byte index, string resultXml, IStringLocalizer localizer)
    {
        string? entry = (classId, index) switch
        {
            (ClockClass, 2 or 5 or 6) => "clock.time.get",
            (DisconnectClass, 2) => "disconnect.output-state.get",
            (DisconnectClass, 3) => "disconnect.control-state.get",
            _ => null,
        };

        if (entry is null)
        {
            return null;
        }

        string shown = CosemResultFormatter.Format(entry, resultXml, localizer);
        return string.Equals(shown, resultXml, StringComparison.Ordinal) ? null : shown;
    }

    private static bool IsScalerUnit(ushort classId, byte index) =>
        CosemInterfaceClasses.Find(classId)?.Attributes.Any(a => a.Index == index && a.DataType == "scal_unit_type") == true
        || classId == RegisterClass && index == 3;

    private static string? ScalerUnit(XElement data, IStringLocalizer localizer)
    {
        if (ScalerAndUnit(data) is not { } pair)
        {
            return null;
        }

        string text = localizer.Text(CosemUiTexts.ScalerUnit, new
        {
            Scaler = pair.Scaler.ToString(CultureInfo.InvariantCulture),
            Unit = CosemUnits.Name(pair.Unit),
        });

        return "{" + text + "}";
    }

    private static (int Scaler, int Unit)? ScalerAndUnit(XElement data)
    {
        List<XElement> items = [.. data.Elements()];
        if (data.Name.LocalName != "Structure" || items.Count != 2 || Integer(items[0]) is not { } scaler || Integer(items[1]) is not { } unit)
        {
            return null;
        }

        // A malformed pair can hold a number outside int: it does not read, rather than throw while the page renders.
        if (scaler is < int.MinValue or > int.MaxValue || unit is < int.MinValue or > int.MaxValue)
        {
            return null;
        }

        return ((int)scaler, (int)unit);
    }

    private static CosemValueTable? Table(ushort classId, byte index, XElement data, IStringLocalizer localizer)
    {
        List<XElement> rows = [.. data.Elements()];
        if (data.Name.LocalName != "Array" || rows.Count == 0 || rows.Exists(r => r.Name.LocalName != "Structure"))
        {
            return null;
        }

        List<TextDefinition>? named = (classId, index) switch
        {
            (AssociationClass, 2) =>
            [
                CosemUiTexts.HeaderClassId, CosemUiTexts.HeaderVersion, CosemUiTexts.HeaderLogicalName, CosemUiTexts.HeaderAccessRights,
            ],
            (ProfileClass, 3) =>
            [
                CosemUiTexts.HeaderClassId, CosemUiTexts.HeaderLogicalName, CosemUiTexts.HeaderAttributeIndex, CosemUiTexts.HeaderDataIndex,
            ],
            _ => null,
        };

        int columns = rows.Max(r => r.Elements().Count());
        List<string> headers = named is null || named.Count != columns
            ? [.. Enumerable.Range(1, columns).Select(i => i.ToString(CultureInfo.InvariantCulture))]
            : [.. named.Select(t => localizer.Text(t))];

        bool useNames = named is not null && named.Count == columns;
        List<IReadOnlyList<string>> body = [];
        foreach (XElement row in rows)
        {
            List<string> cells = [];
            int column = 0;
            foreach (XElement item in row.Elements())
            {
                bool isName = useNames && named![column] == CosemUiTexts.HeaderLogicalName;
                bool isRights = useNames && named![column] == CosemUiTexts.HeaderAccessRights;
                bool isLeftOut = IsBuffer(classId, index) && item.Name.LocalName == "None";
                cells.Add((isLeftOut, isRights) switch
                {
                    (true, _) => localizer.Text(CosemUiTexts.NotSent),
                    (_, true) => AccessRights(item, localizer),
                    _ => Cell(item, isName, localizer),
                });
                column++;
            }

            body.Add(cells);
        }

        return new CosemValueTable(headers, body);
    }

    // access_right_ln: a structure of the attribute rights (an array) and the method rights (an array); show how many of each.
    private static string AccessRights(XElement rights, IStringLocalizer localizer)
    {
        List<XElement> parts = [.. rights.Elements()];
        if (rights.Name.LocalName != "Structure" || parts.Count != 2)
        {
            return Cell(rights, false, localizer);
        }

        return localizer.Text(CosemUiTexts.AccessRightsCount, new
        {
            Attributes = parts[0].Elements().Count(),
            Methods = parts[1].Elements().Count(),
        });
    }

    private static string Cell(XElement item, bool logicalName, IStringLocalizer localizer)
    {
        string element = item.Name.LocalName;
        string? value = item.Attribute("Value")?.Value;

        return element switch
        {
            "Structure" => "{" + string.Join(", ", item.Elements().Select(e => Cell(e, false, localizer))) + "}",
            "Array" => "[" + string.Join(", ", item.Elements().Select(e => Cell(e, false, localizer))) + "]",
            "Boolean" => Boolean(value),
            "OctetString" => OctetString(value, logicalName, localizer),
            "String" or "StringUTF8" => value ?? string.Empty,
            "Hidden" => localizer.Text(CosemUiTexts.Hidden),
            _ when Integer(item) is { } number => number.ToString(CultureInfo.InvariantCulture),
            _ when element.StartsWith("Int", StringComparison.Ordinal) || element.StartsWith("UInt", StringComparison.Ordinal) =>
                item.ToString(SaveOptions.DisableFormatting),
            _ => value ?? item.ToString(SaveOptions.DisableFormatting),
        };
    }

    private static string Boolean(string? value) => value switch
    {
        null => string.Empty,
        "00" => "false",
        "01" => "true",
        _ => value.ToLowerInvariant(),
    };

    private static string OctetString(string? value, bool logicalName, IStringLocalizer localizer)
    {
        if (!TryHex(value, out byte[] bytes))
        {
            return value ?? string.Empty;
        }

        // Any 12-byte octet string is tried as a clock: CosemDateTime.FromBytes rejects bytes that are not a valid date-time,
        // and the clock text then returns the XML unchanged, so a 12-byte value that is not a clock falls through to text or hex.
        if (bytes.Length == 12 && CosemResultFormatter.Format("clock.time.get", $"""<OctetString Value="{value}" />""", localizer) is { } clock
            && !clock.StartsWith('<'))
        {
            return clock;
        }

        if (logicalName && bytes.Length == LogicalNameLength)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes[0]}-{bytes[1]}:{bytes[2]}.{bytes[3]}.{bytes[4]}.{bytes[5]}");
        }

        if (bytes.Length > 0 && Array.TrueForAll(bytes, b => b is >= 0x20 and <= 0x7E))
        {
            return Encoding.ASCII.GetString(bytes);
        }

        return value!;
    }

    // The integer types Gurux writes in hexadecimal, by width; null for anything else.
    private static decimal? Integer(XElement item)
    {
        string? value = item.Attribute("Value")?.Value;
        (int Bits, bool Signed)? type = item.Name.LocalName switch
        {
            "Int8" => (8, true),
            "Int16" => (16, true),
            "Int32" => (32, true),
            "Int64" => (64, true),
            "UInt8" or "Enum" => (8, false),
            "UInt16" => (16, false),
            "UInt32" => (32, false),
            "UInt64" => (64, false),
            _ => null,
        };

        if (type is not { } t || value is null || !ulong.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong raw))
        {
            return null;
        }

        if (value.Length != t.Bits / 4)
        {
            return null;
        }

        if (!t.Signed)
        {
            return raw;
        }

        if (t.Bits == 64)
        {
            return unchecked((long)raw);
        }

        long half = 1L << (t.Bits - 1);
        return (long)raw >= half ? (long)raw - (half << 1) : (long)raw;
    }

    private static bool TryHex(string? value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(value) || value.Length % 2 != 0)
        {
            return false;
        }

        try
        {
            bytes = Convert.FromHexString(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
