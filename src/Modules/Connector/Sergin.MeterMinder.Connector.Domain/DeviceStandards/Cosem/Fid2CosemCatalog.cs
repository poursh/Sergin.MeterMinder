namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

/// <summary>The FID2 requests: the clock time and the disconnect control.</summary>
public static class Fid2CosemCatalog
{
    private const ushort ClockClass = 8;
    private const string ClockObis = "0-0:1.0.0.255";
    private const ushort DisconnectClass = 70;
    private const string DisconnectObis = "0-0:96.3.10.255";

    public static CosemCatalog Instance { get; } = new(
    [
        new("clock.time.get", ClockClass, ClockObis, CosemOperation.Get, 2, CosemValueKind.None, false),
        new("clock.time.set-now", ClockClass, ClockObis, CosemOperation.Set, 2, CosemValueKind.HesTimeNow, true),
        new("clock.time.set", ClockClass, ClockObis, CosemOperation.Set, 2, CosemValueKind.ClockValue, true),
        new("disconnect.output-state.get", DisconnectClass, DisconnectObis, CosemOperation.Get, 2, CosemValueKind.None, false),
        new("disconnect.control-state.get", DisconnectClass, DisconnectObis, CosemOperation.Get, 3, CosemValueKind.None, false),
        new("disconnect.remote-disconnect", DisconnectClass, DisconnectObis, CosemOperation.Action, 1, CosemValueKind.ActionZero, true),
        new("disconnect.remote-reconnect", DisconnectClass, DisconnectObis, CosemOperation.Action, 2, CosemValueKind.ActionZero, true),
        new("clock.time-zone.set", ClockClass, ClockObis, CosemOperation.Set, 3, CosemValueKind.TypedValue, true),
        new("profile.load-profile-1.capture", 7, "1-0:99.1.0.255", CosemOperation.Action, 2, CosemValueKind.ActionZero, true),
    ]);
}
