using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>The COSEM catalogs of the device standards, with no database.</summary>
public class CosemCatalogTests
{
    [Fact]
    public void Fid2_catalog_has_the_seven_entries()
    {
        CosemCatalog catalog = DeviceStandards.Fid2.Catalog;

        Assert.Equal(
            [
                "clock.time.get",
                "clock.time.set-now",
                "clock.time.set",
                "disconnect.output-state.get",
                "disconnect.control-state.get",
                "disconnect.remote-disconnect",
                "disconnect.remote-reconnect",
            ],
            catalog.Entries.Select(e => e.Key));

        Assert.Equal(
            new CosemCatalogEntry("clock.time.set", 8, "0-0:1.0.0.255", CosemOperation.Set, 2, CosemValueKind.ClockValue, true),
            catalog.Find("clock.time.set"));
        Assert.Equal(
            new CosemCatalogEntry("disconnect.remote-disconnect", 70, "0-0:96.3.10.255", CosemOperation.Action, 1, CosemValueKind.ActionZero, true),
            catalog.Find("disconnect.remote-disconnect"));
    }

    [Fact]
    public void Generic_catalog_is_empty()
        => Assert.Empty(DeviceStandards.Generic.Catalog.Entries);

    [Fact]
    public void Find_unknown_key_returns_null()
        => Assert.Null(DeviceStandards.Fid2.Catalog.Find("nope"));

    [Fact]
    public void Duplicate_key_is_refused()
    {
        var entry = new CosemCatalogEntry("a", 8, "0-0:1.0.0.255", CosemOperation.Get, 2, CosemValueKind.None, false);

        Assert.Throws<ArgumentException>(() => new CosemCatalog([entry, entry]));
    }
}
