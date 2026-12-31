using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

/// <summary>
/// A meter's object list against its expected firmware's: the state and what differs, each group sorted by class id, then OBIS
/// code. Access modes are not compared: they depend on the association that read the list. <c>ObjectListStateSql</c> is the
/// same rule in SQL; both are tested with the same cases.
/// </summary>
public sealed class ObjectListComparison
{
    private ObjectListComparison(ObjectListState state) => State = state;

    public ObjectListState State { get; }

    /// <summary>In the firmware's list, not on the meter.</summary>
    public IReadOnlyList<CosemObjectRow> Missing { get; private init; } = [];

    /// <summary>On the meter, not in the firmware's list.</summary>
    public IReadOnlyList<CosemObjectRow> Extra { get; private init; } = [];

    /// <summary>On both, in different versions; in neither of the other groups.</summary>
    public IReadOnlyList<ObjectVersionDifference> OtherVersion { get; private init; } = [];

    /// <param name="firmware">The expected firmware's rows, an object at most once; null when it has no list.</param>
    /// <param name="device">The rows the meter listed, an object at most once; null when it was never discovered.</param>
    public static ObjectListComparison Of(IReadOnlyCollection<CosemObjectRow>? firmware, IReadOnlyCollection<CosemObjectRow>? device)
    {
        if (firmware is null)
        {
            return new ObjectListComparison(ObjectListState.NoFirmwareList);
        }

        if (device is null)
        {
            return new ObjectListComparison(ObjectListState.NotDiscovered);
        }

        var expected = firmware.ToDictionary(row => (row.ClassId, row.Obis));
        var listed = device.ToDictionary(row => (row.ClassId, row.Obis));

        CosemObjectRow[] missing = Sorted(firmware.Where(row => !listed.ContainsKey((row.ClassId, row.Obis))));
        CosemObjectRow[] extra = Sorted(device.Where(row => !expected.ContainsKey((row.ClassId, row.Obis))));
        ObjectVersionDifference[] otherVersion =
        [
            .. Sorted(firmware.Where(row => listed.TryGetValue((row.ClassId, row.Obis), out CosemObjectRow found) && found.Version != row.Version))
                .Select(row => new ObjectVersionDifference(row.ClassId, row.Obis, row.Version, listed[(row.ClassId, row.Obis)].Version)),
        ];

        return new ObjectListComparison(
            missing.Length + extra.Length + otherVersion.Length == 0 ? ObjectListState.Matches : ObjectListState.Differs)
        {
            Missing = missing,
            Extra = extra,
            OtherVersion = otherVersion,
        };
    }

    private static CosemObjectRow[] Sorted(IEnumerable<CosemObjectRow> rows)
        => [.. rows.OrderBy(row => row.ClassId).ThenBy(row => row.Obis, StringComparer.Ordinal)];
}

/// <summary>An object both lists hold, in different versions.</summary>
public sealed record ObjectVersionDifference(ushort ClassId, string Obis, byte FirmwareVersion, byte DeviceVersion) : IValueObject;
