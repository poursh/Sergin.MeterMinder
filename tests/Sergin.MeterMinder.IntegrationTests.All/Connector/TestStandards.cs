using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>The standards the product ships: Generic, FID2 and Goldcard DCU.</summary>
internal static class TestStandards
{
    public static DeviceStandardRegistry Registry { get; } = DeviceStandardRegistry.FromAssemblies([typeof(IDeviceStandard).Assembly]);

    public static IDeviceStandard Generic => DeviceStandardRegistry.Generic;

    public static IDeviceStandard Fid2 { get; } = Registry.Get(DeviceStandardCode.Fid2);

    public static IDeviceStandard GoldcardDcu { get; } = Registry.Get(DeviceStandardCode.GoldcardDcu);
}
