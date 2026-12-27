using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// What the COSEM page's tree lists: the objects the meter reported in its association's object_list when one was read
/// (even an empty list: the meter listed nothing), else the list of the firmware the device expects, else the device
/// standard's list. A stored object keeps the standard's key, name and rows when the standard lists the
/// same OBIS code with the same class. The meter's access rights only ever remove Get buttons: writes still follow the
/// standard's catalog alone.
/// </summary>
/// <param name="Objects">The tree's objects, in order.</param>
/// <param name="Discovered">The meter's objects by OBIS code (<c>A-B:C.D.E.F</c>); empty without a stored list.</param>
/// <param name="AssociationVersion">The version of the association's own entry in the stored list, else 0.</param>
/// <param name="ReadAtUtc">When the stored list was read; null without one.</param>
/// <param name="FirmwareVersion">The firmware whose list the tree shows; null when it shows another.</param>
public sealed record CosemTreeSource(
    IReadOnlyList<CosemObjectDefinition> Objects,
    IReadOnlyDictionary<string, CosemDiscoveredObject> Discovered,
    byte AssociationVersion,
    DateTime? ReadAtUtc,
    string? FirmwareVersion = null)
{
    /// <summary>The standard's list alone, for a page that has read no stored list (yet).</summary>
    public static CosemTreeSource Standard(CosemObjectList standard)
    {
        ArgumentNullException.ThrowIfNull(standard);

        return new(standard.Objects, new Dictionary<string, CosemDiscoveredObject>(StringComparer.Ordinal), 0, null);
    }

    /// <summary>
    /// The stored list when the meter was read, else the expected firmware's list, else the standard's. A firmware's rows are
    /// not the meter's: no access mode is known, so every attribute keeps its Get.
    /// </summary>
    public static CosemTreeSource From(CosemObjectListResponse stored, CosemObjectList standard)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(standard);

        if (stored.Objects.Count == 0)
        {
            // A read that listed nothing is a result: the meter has no objects to show, whatever the firmware's list holds.
            if (stored.ReadAtUtc is not null)
            {
                return new([], new Dictionary<string, CosemDiscoveredObject>(StringComparer.Ordinal), 0, stored.ReadAtUtc);
            }

            return stored.Firmware is { Objects: { } rows, Version: { } version } ? FromFirmware(rows, version, standard) : Standard(standard);
        }

        // One object per OBIS code: the table's key allows two classes on one code, which no meter reports.
        var discovered = new Dictionary<string, CosemDiscoveredObject>(StringComparer.Ordinal);
        var objects = new List<CosemObjectDefinition>(stored.Objects.Count);
        foreach (CosemDiscoveredObject found in stored.Objects)
        {
            if (!discovered.TryAdd(found.Obis, found))
            {
                continue;
            }

            objects.Add(Known(standard, found.ClassId, found.Obis, found.Version));
        }

        return new(objects, discovered, CosemAccess.VersionOf(stored.Objects), stored.ReadAtUtc);
    }

    private static CosemTreeSource FromFirmware(IReadOnlyList<CosemObjectRow> rows, string version, CosemObjectList standard)
    {
        // One object per OBIS code, as for a meter's list: the first row wins (a hand edit may hold two classes on one code).
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var objects = new List<CosemObjectDefinition>(rows.Count);
        foreach (CosemObjectRow row in rows.Where(row => seen.Add(row.Obis)))
        {
            objects.Add(Known(standard, row.ClassId, row.Obis, row.Version));
        }

        return new(objects, new Dictionary<string, CosemDiscoveredObject>(StringComparer.Ordinal), 0, null, version);
    }

    // The standard's own object, with its names and rows, in the version the list gives; else the object by its code alone.
    private static CosemObjectDefinition Known(CosemObjectList standard, ushort classId, string obis, byte version) =>
        standard.Find(obis) is { } known && known.ClassId == classId
            ? known with { Version = version }
            : new CosemObjectDefinition(obis, classId, version, obis);

    /// <summary>The OBIS code written <c>A-B:C.D.E.F</c>, from that form or <c>A.B.C.D.E.F</c>; null when malformed.</summary>
    public static string? Normalize(string obis)
    {
        ErrorOr<byte[]> parsed = Obis.Parse(obis);
        return parsed.IsError ? null : Obis.Format(parsed.Value);
    }

    /// <summary>The object with <paramref name="obis"/> (dashed or dotted), or null.</summary>
    public CosemObjectDefinition? Find(string obis) =>
        Normalize(obis) is { } code ? Objects.FirstOrDefault(item => string.Equals(item.Obis, code, StringComparison.Ordinal)) : null;

    /// <summary>The object's own rows when it lists any, else its interface class: the known one, else numbered attributes up to the highest the meter listed.</summary>
    public CosemInterfaceClass ClassFor(CosemObjectDefinition obj)
    {
        ArgumentNullException.ThrowIfNull(obj);

        if (obj.HasOwnRows)
        {
            return new CosemInterfaceClass(obj.ClassId, obj.Key, obj.Attributes ?? [], obj.Methods ?? []);
        }

        if (CosemInterfaceClasses.Find(obj.ClassId) is { } known)
        {
            return known;
        }

        byte count = Discovered.TryGetValue(obj.Obis, out CosemDiscoveredObject? found) && found.Attributes.Count > 0
            ? found.Attributes.Max(item => item.Index)
            : (byte)0;

        return CosemInterfaceClasses.Fallback(obj.ClassId, count);
    }

    /// <summary>
    /// False only when the meter listed the object and gave the attribute an access mode without read; an object or index it
    /// did not list is not refused here (the meter answers for itself).
    /// </summary>
    public bool MeterAllowsRead(CosemObjectDefinition obj, byte index)
    {
        ArgumentNullException.ThrowIfNull(obj);

        if (!Discovered.TryGetValue(obj.Obis, out CosemDiscoveredObject? found)
            || found.Attributes.FirstOrDefault(item => item.Index == index) is not { } access)
        {
            return true;
        }

        return CosemAccess.CanRead(AssociationVersion, access.Mode);
    }
}
