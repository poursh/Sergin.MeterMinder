using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The COSEM catalogs of the device standards, with no database.</summary>
public class CosemCatalogTests
{
    [Fact]
    public void Fid2_catalog_has_the_nine_entries()
    {
        CosemCatalog catalog = TestStandards.Fid2.Catalog;

        Assert.Equal(
            [
                "clock.time.get",
                "clock.time.set-now",
                "clock.time.set",
                "disconnect.output-state.get",
                "disconnect.control-state.get",
                "disconnect.remote-disconnect",
                "disconnect.remote-reconnect",
                "clock.time-zone.set",
                "profile.load-profile-1.capture",
            ],
            catalog.Entries.Select(e => e.Key));

        Assert.Equal(
            new CosemCatalogEntry("clock.time.set", 8, "0-0:1.0.0.255", CosemOperation.Set, 2, CosemValueKind.ClockValue, true),
            catalog.Find("clock.time.set"));
        Assert.Equal(
            new CosemCatalogEntry("disconnect.remote-disconnect", 70, "0-0:96.3.10.255", CosemOperation.Action, 1, CosemValueKind.ActionZero, true),
            catalog.Find("disconnect.remote-disconnect"));
    }

    // A gateway measures nothing and has no disconnector.
    [Fact]
    public void Gateway_is_offered_the_clock_only()
    {
        Assert.Equal(
            ["clock.time.get", "clock.time.set-now", "clock.time.set", "clock.time-zone.set"],
            TestStandards.Registry.CatalogOf(Fid2Standard.StandardCode, DeviceKind.Gateway).Entries.Select(e => e.Key));
        Assert.Equal(["association.current", "clock"], TestStandards.Registry.ObjectsOf(Fid2Standard.StandardCode, DeviceKind.Gateway).Objects.Select(o => o.Key));
        Assert.Empty(TestStandards.Registry.CatalogOf(DeviceStandardCode.Generic, DeviceKind.Gateway).Entries);
        Assert.Same(TestStandards.Fid2.Catalog, TestStandards.Registry.CatalogOf(Fid2Standard.StandardCode, DeviceKind.Meter));
        Assert.Same(TestStandards.Fid2.Objects, TestStandards.Registry.ObjectsOf(Fid2Standard.StandardCode, DeviceKind.Meter));
    }

    [Fact]
    public void Fid2_lists_eleven_objects()
    {
        CosemObjectList objects = TestStandards.Fid2.Objects;

        Assert.Equal(11, objects.Objects.Count);
        Assert.Equal(3, objects.Find("0-0:40.0.0.255")!.Version);
        Assert.Equal(1, objects.Find("0-0:96.3.10.255")!.Version);
    }

    [Fact]
    public void Every_fid2_catalog_entry_targets_a_listed_object()
    {
        foreach (CosemCatalogEntry entry in TestStandards.Fid2.Catalog.Entries)
        {
            CosemObjectDefinition? definition = TestStandards.Fid2.Objects.Find(entry.Obis);

            Assert.True(definition is not null, entry.Key);
            Assert.Equal(entry.ClassId, definition.ClassId);
        }
    }

    [Fact]
    public void Find_accepts_dotted_obis()
        => Assert.Equal("register.voltage-l1", TestStandards.Fid2.Objects.Find("1.0.32.7.0.255")?.Key);

    [Fact]
    public void Duplicate_object_throws()
    {
        var definition = new CosemObjectDefinition("a", 1, 0, "1-0:0.8.0.255");

        Assert.Throws<ArgumentException>(() => new CosemObjectList([definition, definition with { Key = "b" }]));
    }

    [Fact]
    public void Two_classes_may_share_an_obis_code()
    {
        var image = new CosemObjectDefinition("image", 18, 0, "0-0:25.8.0.255");
        var log = new CosemObjectDefinition("log", 49, 0, "0-0:25.8.0.255");
        var objects = new CosemObjectList([image, log]);

        Assert.Same(image, objects.Find("0-0:25.8.0.255", 18));
        Assert.Same(log, objects.Find("0.0.25.8.0.255", 49));
        Assert.Null(objects.Find("0-0:25.8.0.255", 1));
        Assert.Same(image, objects.Find("0-0:25.8.0.255"));
        Assert.Throws<ArgumentException>(() => new CosemObjectList([image, log, log with { Key = "other" }]));
    }

    [Fact]
    public void Generic_has_no_objects()
        => Assert.Empty(TestStandards.Generic.Objects.Objects);

    [Fact]
    public void Time_zone_set_is_typed_value()
        => Assert.Equal(CosemValueKind.TypedValue, TestStandards.Fid2.Catalog.Find("clock.time-zone.set")?.ValueKind);

    [Fact]
    public void Generic_catalog_is_empty()
        => Assert.Empty(TestStandards.Generic.Catalog.Entries);

    [Fact]
    public void Find_unknown_key_returns_null()
        => Assert.Null(TestStandards.Fid2.Catalog.Find("nope"));

    [Fact]
    public void Duplicate_key_is_refused()
    {
        var entry = new CosemCatalogEntry("a", 8, "0-0:1.0.0.255", CosemOperation.Get, 2, CosemValueKind.None, false);

        Assert.Throws<ArgumentException>(() => new CosemCatalog([entry, entry]));
    }

    [Fact]
    public void Goldcard_starts_with_the_clock()
    {
        Assert.Equal(
            ["clock.time.get", "clock.time.set-now", "clock.time.set", "clock.time-zone.set"],
            TestStandards.GoldcardDcu.Catalog.Entries.Select(entry => entry.Key).Take(4));
        Assert.Equal(
            ["clock", "goldcard.serial-number", "goldcard.firmware-version"], TestStandards.GoldcardDcu.Objects.Objects.Select(item => item.Key).Take(3));
    }
}
