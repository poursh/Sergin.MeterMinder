using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>The standards of the simulator's devices, by code: the seed looks them up, as it references no integration.</summary>
internal static class ConnectorDevSeedStandards
{
    public static DeviceStandardCode Fid2 { get; } = new("fid2");

    public static DeviceStandardCode GoldcardDcu { get; } = new("goldcard-dcu");
}
