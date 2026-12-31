using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;

/// <summary>The COSEM objects an FID2 meter lists, with the interface class version of each.</summary>
public static class Fid2CosemObjects
{
    public static CosemObjectList Instance { get; } = new(
    [
        new("association.current", 15, 3, "0-0:40.0.0.255"),
        new("data.demand-integration-period", 1, 0, "1-0:0.8.0.255"),
        new("data.load-profile-interval", 1, 0, "1-0:0.8.4.255"),
        new("register.active-energy-import", 3, 0, "1-0:1.8.0.255"),
        new("register.active-energy-export", 3, 0, "1-0:2.8.0.255"),
        new("register.active-power-import", 3, 0, "1-0:1.7.0.255"),
        new("register.voltage-l1", 3, 0, "1-0:32.7.0.255"),
        new("profile.load-profile-1", 7, 1, "1-0:99.1.0.255"),
        new("profile.standard-event-log", 7, 1, "0-0:99.98.0.255"),
        ClockCosem.Clock,
        new("disconnector", 70, 1, "0-0:96.3.10.255"),
    ]);
}
