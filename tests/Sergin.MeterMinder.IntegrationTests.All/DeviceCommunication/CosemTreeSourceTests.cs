using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>What the COSEM page's tree lists, by what the meter listed, what the firmware's list holds and the standard's list.</summary>
public sealed class CosemTreeSourceTests
{
    private const string Unknown = "9-9:9.9.9.255";

    private static readonly DateTime readAt = new(2026, 12, 20, 10, 30, 0, DateTimeKind.Utc);

    private static readonly CosemObjectList standard = TestStandards.Fid2.Objects;

    private static readonly CosemObjectRow[] firmwareRows = [ObjectListCases.Clock, ObjectListCases.Energy, new(3333, Unknown, 0)];

    [Fact]
    public void Device_list_wins()
    {
        CosemDiscoveredObject found = Discovered(ObjectListCases.Clock with { Version = 1 });

        var source = CosemTreeSource.From(Response(readAt, [found], firmwareRows), standard);

        CosemObjectDefinition only = Assert.Single(source.Objects);
        Assert.Equal(found.Obis, only.Obis);
        Assert.Equal(readAt, source.ReadAtUtc);
        Assert.Null(source.FirmwareVersion);
        Assert.Contains((found.ClassId, found.Obis), source.Discovered.Keys);
    }

    [Fact]
    public void Successful_empty_read_is_an_empty_tree()
    {
        var source = CosemTreeSource.From(Response(readAt, [], firmwareRows), standard);

        Assert.Empty(source.Objects);
        Assert.Equal(readAt, source.ReadAtUtc);
        Assert.Null(source.FirmwareVersion);
    }

    [Fact]
    public void Firmware_list_when_not_discovered()
    {
        var source = CosemTreeSource.From(Response(null, [], firmwareRows), standard);

        Assert.Equal("1.1.0", source.FirmwareVersion);
        Assert.Null(source.ReadAtUtc);
        Assert.Equal(3, source.Objects.Count);
        CosemObjectDefinition clock = Assert.Single(source.Objects, item => item.Obis == ObjectListCases.Clock.Obis);
        Assert.Equal(standard.Find(ObjectListCases.Clock.Obis)!.Key, clock.Key);
        Assert.Equal(Unknown, Assert.Single(source.Objects, item => item.ClassId == 3333).Key);
    }

    [Fact]
    public void Firmware_rows_keep_every_get()
    {
        var source = CosemTreeSource.From(Response(null, [], firmwareRows), standard);

        foreach (CosemObjectDefinition item in source.Objects)
        {
            Assert.All(Enumerable.Range(1, 9), index => Assert.True(source.MeterAllowsRead(item, (byte)index)));
        }
    }

    // Only a meter that names its selectors, and leaves by-entry out, has said no. IDIS makes by-range alone mandatory.
    // A list with 0 counts from 0 (the Gurux DLMS server does by default), so its 1 may be by-entry.
    [Theory]
    [InlineData(null, true)]
    [InlineData(new byte[] { 1 }, false)]
    [InlineData(new byte[] { 2 }, true)]
    [InlineData(new byte[] { 1, 2 }, true)]
    [InlineData(new byte[] { 0, 1 }, true)]
    public void By_entry_is_refused_only_when_the_meter_lists_other_selectors(byte[]? selectors, bool expected)
    {
        CosemObjectDefinition profile = standard.Find("1-0:99.1.0.255")!;
        var listed = new CosemDiscoveredObject(profile.ClassId, 1, profile.Obis, [new CosemAccessItem(2, 1, selectors)], []);

        var source = CosemTreeSource.From(Response(readAt, [listed], null), standard);

        Assert.Equal(expected, source.MeterReadsByEntry(profile, 2));
        Assert.True(source.MeterReadsByEntry(profile, 3));
        Assert.True(CosemTreeSource.Standard(standard).MeterReadsByEntry(profile, 2));
    }

    [Theory]
    [InlineData("firmware")]
    [InlineData("discovered")]
    public void Both_classes_of_one_code_are_listed(string origin)
    {
        CosemObjectRow twin = ObjectListCases.Energy with { ClassId = 1 };
        CosemObjectRow[] rows = [ObjectListCases.Energy, twin];

        var source = CosemTreeSource.From(
            origin == "firmware" ? Response(null, [], rows) : Response(readAt, [.. rows.Select(Discovered)], null), standard);

        Assert.Equal([ObjectListCases.Energy.ClassId, 1], source.Objects.Select(item => item.ClassId));
        Assert.Same(source.Objects[0], source.Find(twin.Obis));
        Assert.Same(source.Objects[1], source.Find(twin.Obis, 1));

        // Only the class the standard lists has the standard's name.
        Assert.NotEqual(twin.Obis, source.Objects[0].Key);
        Assert.Equal(twin.Obis, source.Objects[1].Key);
    }

    [Fact]
    public void Standard_when_neither()
    {
        var source = CosemTreeSource.From(Response(null, [], null), standard);

        Assert.Equal(standard.Objects, source.Objects);
        Assert.Null(source.FirmwareVersion);
        Assert.Null(source.ReadAtUtc);
    }

    [Theory]
    [InlineData("standard")]
    [InlineData("firmware")]
    [InlineData("discovered")]
    public void An_object_with_its_own_rows_shows_only_them(string origin)
    {
        var own = new CosemObjectDefinition(
            "own", 1, 0, "0-0:96.50.0.255", "own.name", [new CosemAttributeDefinition(2, "value", "visible-string", false)], [new CosemMethodDefinition(139, "reboot")]);
        var row = new CosemObjectRow(1, own.Obis, 1);
        CosemObjectListResponse stored = origin switch
        {
            "firmware" => Response(null, [], [row]),
            "discovered" => Response(readAt, [Discovered(row)], null),
            _ => Response(null, [], null),
        };

        var source = CosemTreeSource.From(stored, new CosemObjectList([own]));

        CosemObjectDefinition shown = Assert.Single(source.Objects);
        Assert.Equal("own.name", shown.NameKey);
        Assert.Equal(origin == "standard" ? 0 : 1, shown.Version);
        CosemInterfaceClass rows = source.ClassFor(shown);
        Assert.Equal([2], rows.Attributes.Select(item => (int)item.Index));
        Assert.Equal([139], rows.Methods.Select(item => (int)item.Index));
    }

    [Theory]
    [InlineData(1, "certificates")]
    [InlineData(2, "")]
    public void An_objects_rows_follow_its_version(int version, string sixth)
    {
        var listed = new CosemDiscoveredObject(64, (byte)version, "0-0:43.0.0.255", [.. Enumerable.Range(1, 6).Select(index => new CosemAccessItem((byte)index, 1))], []);
        var source = CosemTreeSource.From(Response(readAt, [listed], null), standard);

        CosemInterfaceClass rows = source.ClassFor(Assert.Single(source.Objects));

        Assert.Equal(6, rows.Attributes.Count);
        Assert.Equal(sixth, rows.Attributes[5].Name);
    }

    private static CosemDiscoveredObject Discovered(CosemObjectRow row) =>
        new(row.ClassId, row.Version, row.Obis, [new CosemAccessItem(2, 1)], []);

    private static CosemObjectListResponse Response(DateTime? readAtUtc, CosemDiscoveredObject[] objects, CosemObjectRow[]? firmware) =>
        new(
            readAtUtc,
            objects,
            new FirmwareComparisonView(
                firmware is null ? null : Guid.CreateVersion7(),
                firmware is null ? null : "1.1.0",
                "1.1.0",
                null,
                firmware,
                ObjectListComparison.Of(firmware, readAtUtc is null ? null : [.. objects.Select(item => new CosemObjectRow(item.ClassId, item.Obis, item.Version))]),
                PromoteBlock.None));
}
