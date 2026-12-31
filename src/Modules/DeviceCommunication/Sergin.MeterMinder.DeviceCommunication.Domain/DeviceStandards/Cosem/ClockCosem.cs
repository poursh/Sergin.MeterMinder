namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

/// <summary>The DLMS clock (class 8) and its requests, which the standards that have a clock share.</summary>
public static class ClockCosem
{
    public const ushort ClassId = 8;

    private const string Obis = "0-0:1.0.0.255";

    public static CosemCatalogEntry TimeGet { get; } =
        new("clock.time.get", ClassId, Obis, CosemOperation.Get, 2, CosemValueKind.None, false);

    public static CosemCatalogEntry TimeSetNow { get; } =
        new("clock.time.set-now", ClassId, Obis, CosemOperation.Set, 2, CosemValueKind.HesTimeNow, true);

    public static CosemCatalogEntry TimeSet { get; } =
        new("clock.time.set", ClassId, Obis, CosemOperation.Set, 2, CosemValueKind.ClockValue, true);

    public static CosemCatalogEntry TimeZoneSet { get; } =
        new("clock.time-zone.set", ClassId, Obis, CosemOperation.Set, 3, CosemValueKind.TypedValue, true);

    public static CosemObjectDefinition Clock { get; } = new("clock", ClassId, 0, Obis);
}
