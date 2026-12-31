using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

/// <summary>
/// The COSEM objects a firmware version offers: the reference a meter's own list is compared with. Its id is the firmware
/// version's, so a version has at most one list; the list may be empty. A list whose firmware copy is removed stays stored, and
/// every reader treats it as absent. It is filled from a meter's list (<see cref="Promote"/>), from the device standard's (<see cref="CreateManual"/>) or by hand; any hand edit makes it
/// <see cref="FirmwareObjectListSource.Manual"/> and forgets the meter it came from.
/// </summary>
public class FirmwareObjectList : AggregateRoot<FirmwareVersionReference>
{
    private readonly List<FirmwareCosemObject> objects = [];

    private FirmwareObjectList() { }

    public FirmwareObjectListSource Source { get; private set; }

    /// <summary>The device profile whose list was promoted; null for a manual list, as the two below.</summary>
    public DeviceProfileId? PromotedFromProfileId { get; private set; }

    /// <summary>DeviceManagement's id text of that device when it was promoted.</summary>
    public string? PromotedFromDeviceText { get; private set; }

    /// <summary>When that device's list was read from the meter.</summary>
    public DateTime? PromotedReadAtUtc { get; private set; }

    /// <summary>
    /// How many changes the list has had. Raised by every change, so the list row itself is modified: the audit stamp is
    /// row-level, and an edit of only the objects would leave who and when unrecorded.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>The objects, each (class id, OBIS code) at most once.</summary>
    public IReadOnlyCollection<FirmwareCosemObject> Objects => objects;

    /// <summary>A list with no objects yet, to be filled by hand.</summary>
    public static FirmwareObjectList CreateEmpty(FirmwareVersionReference id)
    {
        ArgumentNullException.ThrowIfNull(id);

        return new FirmwareObjectList { Id = id, Source = FirmwareObjectListSource.Manual };
    }

    /// <summary>A new list holding <paramref name="rows"/> that came from no meter: a standard's objects, to be edited by hand.</summary>
    public static FirmwareObjectList CreateManual(FirmwareVersionReference id, IReadOnlyCollection<CosemObjectRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        FirmwareObjectList list = CreateEmpty(id);
        list.objects.AddRange(rows.Select(FirmwareCosemObject.Of));

        return list;
    }

    /// <summary>A new list holding a meter's rows.</summary>
    public static FirmwareObjectList Promote(FirmwareVersionReference id, PromotedFrom from, IReadOnlyCollection<CosemObjectRow> rows)
    {
        FirmwareObjectList list = CreateEmpty(id);
        list.ReplaceWith(from, rows);

        return list;
    }

    /// <summary>
    /// Replaces the whole list with a meter's rows. Rows change in place: an object that stays keeps its instance, since EF
    /// refuses two tracked rows with one key.
    /// </summary>
    public void ReplaceWith(PromotedFrom from, IReadOnlyCollection<CosemObjectRow> rows)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(rows);

        var wanted = rows.Select(row => (row.ClassId, row.Obis)).ToHashSet();
        objects.RemoveAll(o => !wanted.Contains((o.ClassId, o.Obis)));
        var kept = objects.ToDictionary(o => (o.ClassId, o.Obis));

        foreach (CosemObjectRow row in rows)
        {
            if (kept.TryGetValue((row.ClassId, row.Obis), out FirmwareCosemObject? existing))
            {
                existing.Use(row.Version);
            }
            else
            {
                objects.Add(FirmwareCosemObject.Of(row));
            }
        }

        Revision++;
        Source = FirmwareObjectListSource.Promoted;
        PromotedFromProfileId = from.ProfileId;
        PromotedFromDeviceText = from.DeviceText;
        PromotedReadAtUtc = from.ReadAtUtc;
    }

    /// <summary>Adds an object; false, changing nothing, when the list already holds it in any version.</summary>
    public bool Add(CosemObjectRow row)
    {
        if (Find(row.ClassId, row.Obis) is not null)
        {
            return false;
        }

        objects.Add(FirmwareCosemObject.Of(row));
        MarkManual();

        return true;
    }

    /// <summary>Removes an object; false, changing nothing, when the list does not hold it.</summary>
    public bool Remove(ushort classId, string obis)
    {
        if (Find(classId, obis) is not { } existing)
        {
            return false;
        }

        objects.Remove(existing);
        MarkManual();

        return true;
    }

    /// <summary>Sets an object's version; false, changing nothing, when the list does not hold it.</summary>
    public bool ChangeVersion(ushort classId, string obis, byte version)
    {
        if (Find(classId, obis) is not { } existing)
        {
            return false;
        }

        existing.Use(version);
        MarkManual();

        return true;
    }

    /// <summary>Empties the list. The firmware still has a list, so a meter that lists objects then differs from it.</summary>
    public void Clear()
    {
        objects.Clear();
        MarkManual();
    }

    private FirmwareCosemObject? Find(ushort classId, string obis) => objects.Find(o => o.ClassId == classId && o.Obis == obis);

    private void MarkManual()
    {
        Revision++;
        Source = FirmwareObjectListSource.Manual;
        PromotedFromProfileId = null;
        PromotedFromDeviceText = null;
        PromotedReadAtUtc = null;
    }
}

/// <summary>Where a firmware's object list comes from. Stored by name.</summary>
public enum FirmwareObjectListSource
{
    /// <summary>Taken from a meter's own list, and not edited since.</summary>
    Promoted,

    /// <summary>Created or last edited by hand.</summary>
    Manual,
}

/// <summary>The meter a list is promoted from: its device profile, DeviceManagement's id text, and when its list was read.</summary>
public sealed record PromotedFrom(DeviceProfileId ProfileId, string DeviceText, DateTime ReadAtUtc) : IValueObject;

/// <summary>One object of a firmware's list. A child of the list.</summary>
public sealed class FirmwareCosemObject
{
    private FirmwareCosemObject() { }

    public ushort ClassId { get; private set; }

    public string Obis { get; private set; } = string.Empty;

    public byte Version { get; private set; }

    internal static FirmwareCosemObject Of(CosemObjectRow row) => new() { ClassId = row.ClassId, Obis = row.Obis, Version = row.Version };

    internal void Use(byte version) => Version = version;
}
