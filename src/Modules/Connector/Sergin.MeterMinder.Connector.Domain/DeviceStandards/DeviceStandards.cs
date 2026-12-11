namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards;

/// <summary>The device standards by code.</summary>
public static class DeviceStandards
{
    public static IDeviceStandard Generic { get; } = new GenericStandard();

    public static IDeviceStandard Fid2 { get; } = new Fid2Standard();

    public static IDeviceStandard Get(DeviceStandardCode code) => code switch
    {
        DeviceStandardCode.Generic => Generic,
        DeviceStandardCode.Fid2 => Fid2,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Unknown device standard code."),
    };
}
