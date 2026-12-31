using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// What the COSEM page's tree lists: the objects the meter reported in its association's object_list when one was read
/// (even an empty list: the meter listed nothing), else the list of the firmware the device expects, else the device
/// standard's list. A stored object keeps the standard's key, name and rows when the standard lists the
/// same OBIS code with the same class. The meter's access rights only ever remove Get buttons: writes still follow the
/// standard's catalog alone.
/// </summary>
/// <param name="Objects">The tree's objects, in order.</param>
/// <param name="Discovered">The meter's objects by class and OBIS code (<c>A-B:C.D.E.F</c>); empty without a stored list.</param>
/// <param name="AssociationVersion">The version of the association's own entry in the stored list, else 0.</param>
/// <param name="ReadAtUtc">When the stored list was read; null without one.</param>
/// <param name="FirmwareVersion">The firmware whose list the tree shows; null when it shows another.</param>
public sealed record CosemTreeSource(
    IReadOnlyList<CosemObjectDefinition> Objects,
    IReadOnlyDictionary<(ushort ClassId, string Obis), CosemDiscoveredObject> Discovered,
    byte AssociationVersion,
    DateTime? ReadAtUtc,
    string? FirmwareVersion = null)
{
    // Profile generic's entry_descriptor (Blue Book, class 7, selective access to the buffer).
    private const byte ByEntrySelector = 2;

    /// <summary>The standard's list alone, for a page that has read no stored list (yet).</summary>
    public static CosemTreeSource Standard(CosemObjectList standard)
    {
        ArgumentNullException.ThrowIfNull(standard);

        return new(standard.Objects, new Dictionary<(ushort, string), CosemDiscoveredObject>(), 0, null);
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
                return new([], new Dictionary<(ushort, string), CosemDiscoveredObject>(), 0, stored.ReadAtUtc);
            }

            return stored.Firmware is { Objects: { } rows, Version: { } version } ? FromFirmware(rows, version, standard) : Standard(standard);
        }

        var discovered = new Dictionary<(ushort, string), CosemDiscoveredObject>();
        var objects = new List<CosemObjectDefinition>(stored.Objects.Count);
        foreach (CosemDiscoveredObject found in stored.Objects)
        {
            if (!discovered.TryAdd((found.ClassId, found.Obis), found))
            {
                continue;
            }

            objects.Add(Known(standard, found.ClassId, found.Obis, found.Version));
        }

        return new(objects, discovered, CosemAccess.VersionOf(stored.Objects), stored.ReadAtUtc);
    }

    private static CosemTreeSource FromFirmware(IReadOnlyList<CosemObjectRow> rows, string version, CosemObjectList standard)
    {
        CosemObjectDefinition[] objects = [.. rows.Select(row => Known(standard, row.ClassId, row.Obis, row.Version))];

        return new(objects, new Dictionary<(ushort, string), CosemDiscoveredObject>(), 0, null, version);
    }

    // The standard's own object, with its names and rows, in the version the list gives; else the object by its code alone.
    private static CosemObjectDefinition Known(CosemObjectList standard, ushort classId, string obis, byte version) =>
        standard.Find(obis, classId) is { } known
            ? known with { Version = version }
            : new CosemObjectDefinition(obis, classId, version, obis);

    /// <summary>The OBIS code written <c>A-B:C.D.E.F</c>, from that form or <c>A.B.C.D.E.F</c>; null when malformed.</summary>
    public static string? Normalize(string obis)
    {
        ErrorOr<byte[]> parsed = Obis.Parse(obis);
        return parsed.IsError ? null : Obis.Format(parsed.Value);
    }

    /// <summary>
    /// The object of <paramref name="classId"/> with <paramref name="obis"/> (dashed or dotted), or null; without a class, the
    /// first one listed with the code.
    /// </summary>
    public CosemObjectDefinition? Find(string obis, ushort? classId = null) =>
        Normalize(obis) is { } code
            ? Objects.FirstOrDefault(item => (classId is null || item.ClassId == classId) && string.Equals(item.Obis, code, StringComparison.Ordinal))
            : null;

    /// <summary>The object's own rows when it lists any, else its interface class: the known one in the object's version, else numbered attributes up to the highest the meter listed.</summary>
    public CosemInterfaceClass ClassFor(CosemObjectDefinition obj)
    {
        ArgumentNullException.ThrowIfNull(obj);

        if (obj.HasOwnRows)
        {
            return new CosemInterfaceClass(obj.ClassId, obj.Key, obj.Attributes ?? [], obj.Methods ?? []);
        }

        if (CosemInterfaceClasses.Find(obj.ClassId, obj.Version) is { } known)
        {
            return known;
        }

        byte count = Discovered.TryGetValue((obj.ClassId, obj.Obis), out CosemDiscoveredObject? found) && found.Attributes.Count > 0
            ? found.Attributes.Max(item => item.Index)
            : (byte)0;

        return CosemInterfaceClasses.Fallback(obj.ClassId, count);
    }

    /// <summary>
    /// False only when the meter listed the object and gave the attribute an access mode without read; an object or index it
    /// did not list is not refused here (the meter answers for itself).
    /// </summary>
    public bool MeterAllowsRead(CosemObjectDefinition obj, byte index) =>
        AccessOf(obj, index) is not { } access || CosemAccess.CanRead(AssociationVersion, access.Mode);

    /// <summary>
    /// False only when the meter named the attribute's access selectors and by-entry is not among them (IDIS makes by-range
    /// alone mandatory); a meter that named none is not refused here (it answers for itself). A list with 0 says nothing:
    /// the buffer has no selector 0, and a DLMS library in use lists its by-range and by-entry as 0 and 1.
    /// </summary>
    public bool MeterReadsByEntry(CosemObjectDefinition obj, byte index) =>
        AccessOf(obj, index)?.Selectors is not { } selectors || selectors.Contains(ByEntrySelector) || selectors.Contains((byte)0);

    // Null when the meter did not list the object or the index.
    private CosemAccessItem? AccessOf(CosemObjectDefinition obj, byte index)
    {
        ArgumentNullException.ThrowIfNull(obj);

        return Discovered.TryGetValue((obj.ClassId, obj.Obis), out CosemDiscoveredObject? found)
            ? found.Attributes.FirstOrDefault(item => item.Index == index)
            : null;
    }
}
