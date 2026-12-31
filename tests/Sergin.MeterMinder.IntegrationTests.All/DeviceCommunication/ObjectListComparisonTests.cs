using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The object list state's rule in C#, which the Differences view follows. No database.</summary>
public sealed class ObjectListComparisonTests
{
    [Theory]
    [MemberData(nameof(ObjectListCases.All), MemberType = typeof(ObjectListCases))]
    public void State_matches_the_case(string name, CosemObjectRow[]? firmware, CosemObjectRow[]? device, ObjectListState expected)
    {
        var comparison = ObjectListComparison.Of(firmware, device);

        Assert.True(expected == comparison.State, $"{name}: expected {expected}, got {comparison.State}.");
        Assert.Equal(expected == ObjectListState.Differs, comparison.Missing.Count + comparison.Extra.Count + comparison.OtherVersion.Count > 0);
    }

    [Fact]
    public void Differences_are_grouped_and_sorted()
    {
        CosemObjectRow same = new(15, "0-0:40.0.0.255", 1);
        CosemObjectRow[] firmware =
        [
            new(8, "0-0:1.0.0.255", 0), new(3, "1-0:2.8.0.255", 0), same, new(3, "1-0:1.8.0.255", 0), new(70, "0-0:96.3.10.255", 0),
            new(1, "0-0:96.1.0.255", 0),
        ];
        CosemObjectRow[] device =
        [
            new(70, "0-0:96.3.10.255", 1), new(7, "1-0:99.1.0.255", 1), same, new(1, "0-0:96.1.0.255", 2), new(3, "1-0:32.7.0.255", 0),
            new(3, "1-0:16.7.0.255", 0),
        ];

        var comparison = ObjectListComparison.Of(firmware, device);

        Assert.Equal(ObjectListState.Differs, comparison.State);
        Assert.Equal([new(3, "1-0:1.8.0.255", 0), new(3, "1-0:2.8.0.255", 0), new(8, "0-0:1.0.0.255", 0)], comparison.Missing);
        Assert.Equal([new(3, "1-0:16.7.0.255", 0), new(3, "1-0:32.7.0.255", 0), new(7, "1-0:99.1.0.255", 1)], comparison.Extra);
        Assert.Equal(
            [new ObjectVersionDifference(1, "0-0:96.1.0.255", 0, 2), new ObjectVersionDifference(70, "0-0:96.3.10.255", 0, 1)],
            comparison.OtherVersion);
    }
}
