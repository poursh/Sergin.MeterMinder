using Sergin.MeterMinder.DeviceCommunication;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The standards the product ships: Generic, FID2 and Goldcard DCU.</summary>
internal static class TestStandards
{
    public static DeviceStandardRegistry Registry { get; } = DeviceStandardRegistry.FromAssemblies(DeviceCommunicationIntegrations.Assemblies);

    public static IDeviceStandard Generic => DeviceStandardRegistry.Generic;

    public static IDeviceStandard Fid2 { get; } = Registry.Get(Fid2Standard.StandardCode);

    public static IDeviceStandard GoldcardDcu { get; } = Registry.Get(GoldcardDcuStandard.StandardCode);
}
