using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>Reads a value a device answered as a table, by its shape. It never gives a secret.</summary>
public static class CosemShapeReader
{
    private static readonly CosemCell hidden = new(null, null, true);
    private static readonly CosemCell empty = new(string.Empty, null, false);

    /// <summary>A list has a row per item, any other value one row; a structure has a column per field, any other item one column.</summary>
    public static ErrorOr<CosemShapeTable> ToTable(CosemShape shape, string xml)
    {
        ErrorOr<XElement> value = CosemShapeSecrets.HideElement(shape, xml);
        if (value.IsError)
        {
            return value.Errors;
        }

        (CosemShape row, IReadOnlyList<XElement> elements) = shape is CosemList list
            ? (list.Item, (IReadOnlyList<XElement>)[.. value.Value.Elements()])
            : (shape, [value.Value]);
        IReadOnlyList<CosemField> fields = row is CosemStructure structure ? structure.Fields : [new CosemField(string.Empty, CosemShapeTextKeys.ValueColumn, row)];

        var rows = elements.Select(element => ReadRow(row, element)).ToList();
        if (rows.Exists(cells => cells is null))
        {
            return Error.Validation("Cosem.Value.Table", "The value has parts within parts, which a table cannot show.");
        }

        // An open value takes as many columns as its longest one has values.
        int[] widths = [.. fields.Select((field, i) => field.Shape is CosemOpen ? rows.Select(cells => cells![i].Count).DefaultIfEmpty(1).Max() : 1)];

        return new CosemShapeTable(
            [.. fields.SelectMany((field, i) => Enumerable.Repeat(field.Shape is CosemOpen ? CosemShapeTextKeys.ValueColumn : field.LabelKey, widths[i]))],
            [.. rows.Select(cells => (IReadOnlyList<CosemCell>)[.. cells!.SelectMany((cell, i) => cell.Concat(Enumerable.Repeat(empty, widths[i] - cell.Count)))])]);
    }

    /// <summary>True when a device may answer <paramref name="element"/> for <paramref name="scalar"/>: devices differ in the width of a number and the type of a text.</summary>
    internal static bool Fits(CosemScalar scalar, XElement element)
    {
        string name = element.Name.LocalName;
        if (element.HasElements)
        {
            return false;
        }

        if (CosemShapeElements.IsText(scalar.DataType))
        {
            return name is "String" or "StringUTF8" || name == CosemShapeElements.OctetString && Bytes(element) is not null;
        }

        return scalar.DataType is "boolean" or "float32" or "float64"
            ? name == CosemShapeElements.ElementOf(scalar.DataType)
            : Integer(element) is not null;
    }

    // One list of cells per field; null when a field has parts of its own.
    private static List<IReadOnlyList<CosemCell>>? ReadRow(CosemShape row, XElement element)
    {
        if (row is not CosemStructure structure)
        {
            return ReadField(row, element) is { } cell ? [cell] : null;
        }

        XElement[] parts = [.. element.Elements()];
        var cells = new List<IReadOnlyList<CosemCell>>();
        for (int i = 0; i < parts.Length; i++)
        {
            if (ReadField(CosemShapeSecrets.Resolve(structure, parts, i)!, parts[i]) is not { } cell)
            {
                return null;
            }

            cells.Add(cell);
        }

        return cells;
    }

    private static IReadOnlyList<CosemCell>? ReadField(CosemShape shape, XElement element) => shape switch
    {
        CosemScalar { Secret: true } => [hidden],
        CosemScalar scalar => [ReadScalar(scalar, element)],
        CosemOpen => [.. element.Elements().Select(ReadAny)],
        CosemEmptyArray or CosemNull => [empty],
        _ => CosemShapeSecrets.Has(shape) ? [hidden] : null,
    };

    private static CosemCell ReadScalar(CosemScalar scalar, XElement element)
    {
        if (CosemShapeElements.Number(element) is { } number)
        {
            string? key = scalar.Choices?.FirstOrDefault(choice => choice.Value == number)?.LabelKey ?? scalar.OtherKey;
            return key is null ? Value(Integer(element)!) : new CosemCell(null, key, false);
        }

        return scalar.Form == CosemTextForm.Hex && element.Name.LocalName == CosemShapeElements.OctetString
            ? Value(Convert.ToHexString(Bytes(element)!))
            : ReadAny(element);
    }

    // A value known by its own type only.
    private static CosemCell ReadAny(XElement element)
    {
        string value = CosemShapeElements.ValueOf(element) ?? string.Empty;
        return element.Name.LocalName switch
        {
            "Float32" when uint.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint bits)
                => bits == uint.MaxValue ? NotSet() : Value(BitConverter.UInt32BitsToSingle(bits).ToString(CultureInfo.InvariantCulture)),
            "Float64" when ulong.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong bits)
                => bits == ulong.MaxValue ? NotSet() : Value(BitConverter.UInt64BitsToDouble(bits).ToString(CultureInfo.InvariantCulture)),
            CosemShapeElements.OctetString when Bytes(element) is { } bytes => Value(ReadBytes(bytes)),
            _ => Value(Integer(element) ?? value),
        };
    }

    private static string ReadBytes(byte[] bytes)
    {
        ErrorOr<CosemDateTime> time = CosemDateTime.FromBytes(bytes);
        if (!time.IsError)
        {
            return time.Value.DateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        return bytes.All(b => b is >= 0x20 and <= 0x7E) ? Encoding.ASCII.GetString(bytes) : Convert.ToHexString(bytes);
    }

    private static string? Integer(XElement element)
    {
        if (CosemShapeElements.Number(element) is { } number)
        {
            return number.ToString(CultureInfo.InvariantCulture);
        }

        return element.Name.LocalName == "UInt64"
            && ulong.TryParse(CosemShapeElements.ValueOf(element), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong large)
            ? large.ToString(CultureInfo.InvariantCulture)
            : null;
    }

    private static byte[]? Bytes(XElement element)
    {
        string value = CosemShapeElements.ValueOf(element) ?? string.Empty;
        return value.Length % 2 == 0 && value.All(char.IsAsciiHexDigit) ? Convert.FromHexString(value) : null;
    }

    private static CosemCell Value(string text) => new(text, null, false);

    private static CosemCell NotSet() => new(null, CosemShapeTextKeys.NotSet, false);
}
