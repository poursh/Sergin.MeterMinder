using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;

/// <summary>The FID2 requests: the clock time and the disconnect control.</summary>
public static class Fid2CosemCatalog
{
    private const ushort DisconnectClass = 70;
    private const string DisconnectObis = "0-0:96.3.10.255";

    public static CosemCatalog Instance { get; } = new(
    [
        ClockCosem.TimeGet,
        ClockCosem.TimeSetNow,
        ClockCosem.TimeSet,
        new("disconnect.output-state.get", DisconnectClass, DisconnectObis, CosemOperation.Get, 2, CosemValueKind.None, false),
        new("disconnect.control-state.get", DisconnectClass, DisconnectObis, CosemOperation.Get, 3, CosemValueKind.None, false),
        new("disconnect.remote-disconnect", DisconnectClass, DisconnectObis, CosemOperation.Action, 1, CosemValueKind.ActionZero, true),
        new("disconnect.remote-reconnect", DisconnectClass, DisconnectObis, CosemOperation.Action, 2, CosemValueKind.ActionZero, true),
        ClockCosem.TimeZoneSet,
        new("profile.load-profile-1.capture", 7, "1-0:99.1.0.255", CosemOperation.Action, 2, CosemValueKind.ActionZero, true),
    ]);
}
