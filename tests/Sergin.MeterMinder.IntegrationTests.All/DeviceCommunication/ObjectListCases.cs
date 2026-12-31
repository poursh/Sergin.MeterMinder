using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The object list state's cases, asked of the rule in C# (<see cref="ObjectListComparisonTests"/>) and of its SQL twin
/// (<see cref="ObjectListStateTests"/>), so the two cannot drift. Null firmware rows: the firmware has no list; null device
/// rows: the meter was never discovered.
/// </summary>
public static class ObjectListCases
{
    public static readonly CosemObjectRow Clock = new(8, "0-0:1.0.0.255", 0);

    public static readonly CosemObjectRow Energy = new(3, "1-0:1.8.0.255", 0);

    public static TheoryData<string, CosemObjectRow[]?, CosemObjectRow[]?, ObjectListState> All { get; } = new()
    {
        { "no list", null, [Clock], ObjectListState.NoFirmwareList },
        { "no list, not discovered", null, null, ObjectListState.NoFirmwareList },
        { "not discovered", [Clock], null, ObjectListState.NotDiscovered },
        { "equal, other order", [Clock, Energy], [Energy, Clock], ObjectListState.Matches },
        { "both empty", [], [], ObjectListState.Matches },
        { "missing", [Clock, Energy], [Clock], ObjectListState.Differs },
        { "extra", [Clock], [Clock, Energy], ObjectListState.Differs },
        { "other version", [Clock], [Clock with { Version = 1 }], ObjectListState.Differs },
        { "same OBIS, other class", [Energy with { ClassId = 1 }], [Energy], ObjectListState.Differs },
    };
}
