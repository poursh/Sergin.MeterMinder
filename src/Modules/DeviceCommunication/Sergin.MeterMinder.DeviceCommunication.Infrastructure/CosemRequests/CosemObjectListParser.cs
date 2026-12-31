using ErrorOr;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

/// <summary>
/// Reads the result of Association LN <c>object_list</c> (class 15, attribute 2) in the DLMS Association's simple XML:
/// an array of <c>(class_id, version, logical_name, (attribute_access, method_access))</c>.
/// </summary>
internal static class CosemObjectListParser
{
    private static readonly Error Malformed = Error.Validation(
        "CosemObjectList.Malformed", "The meter's object list is not in the expected shape.");

    public static ErrorOr<IReadOnlyList<CosemDiscoveredObject>> Parse(string resultXml)
    {
        try
        {
            var root = XElement.Parse(resultXml ?? string.Empty);
            if (root.Name.LocalName != "Array")
            {
                return Malformed;
            }

            var objects = new List<CosemDiscoveredObject>();
            foreach (XElement item in root.Elements())
            {
                CosemDiscoveredObject? parsed = ReadObject(item);
                if (parsed is null)
                {
                    return Malformed;
                }

                objects.Add(parsed);
            }

            return objects;
        }
        catch (XmlException)
        {
            return Malformed;
        }
        catch (FormatException)
        {
            return Malformed;
        }
        catch (OverflowException)
        {
            return Malformed;
        }
    }

    private static CosemDiscoveredObject? ReadObject(XElement item)
    {
        XElement[] fields = [.. item.Elements()];
        if (item.Name.LocalName != "Structure" || fields.Length != 4
            || fields[0].Name.LocalName != "UInt16" || fields[1].Name.LocalName != "UInt8"
            || fields[2].Name.LocalName != "OctetString" || fields[3].Name.LocalName != "Structure")
        {
            return null;
        }

        byte[] name = Convert.FromHexString(HexValue(fields[2]));
        XElement[] access = [.. fields[3].Elements()];
        if (name.Length != 6 || access.Length != 2)
        {
            return null;
        }

        IReadOnlyList<CosemAccessItem>? attributes = ReadAccess(access[0]);
        IReadOnlyList<CosemAccessItem>? methods = ReadAccess(access[1]);
        if (attributes is null || methods is null)
        {
            return null;
        }

        return new CosemDiscoveredObject(
            ushort.Parse(HexValue(fields[0]), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(HexValue(fields[1]), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            Obis.Format(name),
            attributes,
            methods);
    }

    // An item is (id, mode) or, for attributes, (id, mode, access_selectors).
    private static List<CosemAccessItem>? ReadAccess(XElement array)
    {
        if (array.Name.LocalName != "Array")
        {
            return null;
        }

        var items = new List<CosemAccessItem>();
        foreach (XElement item in array.Elements())
        {
            XElement[] parts = [.. item.Elements()];
            if (item.Name.LocalName != "Structure" || parts.Length < 2)
            {
                return null;
            }

            byte? mode = ReadMode(parts[1]);
            if (mode is null)
            {
                return null;
            }

            items.Add(new CosemAccessItem(
                byte.Parse(HexValue(parts[0]), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                mode.Value,
                parts.Length > 2 ? ReadSelectors(parts[2]) : null));
        }

        return items;
    }

    // Null-data, an empty array and a list that cannot be read all count as not given: none is a reason to refuse the object list.
    private static List<byte>? ReadSelectors(XElement element)
    {
        var selectors = new List<byte>();
        foreach (XElement selector in element.Elements())
        {
            if (!byte.TryParse(selector.Attribute("Value")?.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte value))
            {
                return null;
            }

            selectors.Add(value);
        }

        return selectors.Count > 0 ? selectors : null;
    }

    private static byte? ReadMode(XElement element) => element.Name.LocalName switch
    {
        "Boolean" => string.Equals(element.Attribute("Value")?.Value, "true", StringComparison.OrdinalIgnoreCase) ? (byte)1 : (byte)0,
        "Enum" or "UInt8" => byte.Parse(HexValue(element), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
        _ => null,
    };

    private static string HexValue(XElement element) =>
        element.Attribute("Value")?.Value ?? throw new FormatException("A value is missing.");
}

/// <summary>Tells whether a request reads the association's <c>object_list</c>.</summary>
internal static class CosemObjectListAddress
{
    private static readonly byte[] AssociationName = [0, 0, 40, 0, 0, 255];

    public static bool Matches(ushort classId, string obis, byte index)
    {
        if (classId != AssociationObjectList.ClassId || index != AssociationObjectList.Index)
        {
            return false;
        }

        ErrorOr<byte[]> parsed = Obis.Parse(obis);
        return !parsed.IsError && parsed.Value.AsSpan().SequenceEqual(AssociationName);
    }
}
