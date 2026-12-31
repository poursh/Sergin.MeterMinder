using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>What promoting and hand edits do to a firmware's object list and its source. No database.</summary>
public sealed class FirmwareObjectListTests
{
    private static readonly PromotedFrom source =
        new(new DeviceProfileId(Guid.CreateVersion7()), "device-1", new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Created_empty_is_manual()
    {
        var list = FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(Guid.CreateVersion7()));

        Assert.Empty(list.Objects);
        AssertManual(list);
    }

    [Fact]
    public void Replace_keeps_the_instance_of_an_object_that_stays()
    {
        FirmwareObjectList list = Promoted();
        FirmwareCosemObject clock = list.Objects.Single(o => o.ClassId == ObjectListCases.Clock.ClassId);
        PromotedFrom other = source with { DeviceText = "device-2" };

        list.ReplaceWith(other, [ObjectListCases.Clock with { Version = 1 }]);

        Assert.Same(clock, Assert.Single(list.Objects));
        Assert.Equal(1, clock.Version);
        Assert.Equal(FirmwareObjectListSource.Promoted, list.Source);
        Assert.Equal("device-2", list.PromotedFromDeviceText);
    }

    public static TheoryData<string> HandEdits { get; } = ["add", "remove", "change version", "clear"];

    [Theory]
    [MemberData(nameof(HandEdits))]
    public void A_hand_edit_makes_the_list_manual(string edit)
    {
        FirmwareObjectList list = Promoted();

        switch (edit)
        {
            case "add":
                Assert.True(list.Add(new CosemObjectRow(1, "0-0:96.1.0.255", 0)));
                Assert.Equal(3, list.Objects.Count);
                break;
            case "remove":
                Assert.True(list.Remove(ObjectListCases.Clock.ClassId, ObjectListCases.Clock.Obis));
                Assert.Equal(ObjectListCases.Energy.ClassId, Assert.Single(list.Objects).ClassId);
                break;
            case "change version":
                Assert.True(list.ChangeVersion(ObjectListCases.Clock.ClassId, ObjectListCases.Clock.Obis, 1));
                Assert.Equal(1, list.Objects.Single(o => o.ClassId == ObjectListCases.Clock.ClassId).Version);
                break;
            default:
                list.Clear();
                Assert.Empty(list.Objects);
                break;
        }

        AssertManual(list);
    }

    [Fact]
    public void A_refused_edit_changes_nothing()
    {
        FirmwareObjectList list = Promoted();

        Assert.False(list.Add(ObjectListCases.Clock with { Version = 9 }));
        Assert.False(list.Remove(1, ObjectListCases.Clock.Obis));
        Assert.False(list.ChangeVersion(1, ObjectListCases.Clock.Obis, 9));

        Assert.All(list.Objects, o => Assert.Equal(0, o.Version));
        Assert.Equal(2, list.Objects.Count);
        Assert.Equal(FirmwareObjectListSource.Promoted, list.Source);
        Assert.Equal(source.DeviceText, list.PromotedFromDeviceText);
    }

    [Fact]
    public void Revision_rises_by_one_on_each_change_and_not_on_a_refusal()
    {
        FirmwareObjectList list = Promoted();
        int start = list.Revision;

        Assert.True(list.Add(new CosemObjectRow(1, "0-0:96.1.0.255", 0)));
        Assert.True(list.ChangeVersion(1, "0-0:96.1.0.255", 2));
        Assert.True(list.Remove(1, "0-0:96.1.0.255"));
        list.Clear();
        list.ReplaceWith(source, [ObjectListCases.Clock]);
        Assert.Equal(start + 5, list.Revision);

        Assert.False(list.Add(ObjectListCases.Clock));
        Assert.False(list.Remove(9, ObjectListCases.Clock.Obis));
        Assert.False(list.ChangeVersion(9, ObjectListCases.Clock.Obis, 1));
        Assert.Equal(start + 5, list.Revision);
    }

    private static FirmwareObjectList Promoted() => FirmwareObjectList.Promote(
        new FirmwareVersionReference(Guid.CreateVersion7()), source, [ObjectListCases.Clock, ObjectListCases.Energy]);

    private static void AssertManual(FirmwareObjectList list)
    {
        Assert.Equal(FirmwareObjectListSource.Manual, list.Source);
        Assert.Null(list.PromotedFromProfileId);
        Assert.Null(list.PromotedFromDeviceText);
        Assert.Null(list.PromotedReadAtUtc);
    }
}
