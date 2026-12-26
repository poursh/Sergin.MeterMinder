using Sergin.MeterMinder.Connector;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Integrations.Fid2;
using Sergin.MeterMinder.Connector.Integrations.Goldcard;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>The standards the product ships: Generic, FID2 and Goldcard DCU.</summary>
internal static class TestStandards
{
    public static DeviceStandardRegistry Registry { get; } = DeviceStandardRegistry.FromAssemblies(ConnectorIntegrations.Assemblies);

    public static IDeviceStandard Generic => DeviceStandardRegistry.Generic;

    public static IDeviceStandard Fid2 { get; } = Registry.Get(Fid2Standard.StandardCode);

    public static IDeviceStandard GoldcardDcu { get; } = Registry.Get(GoldcardDcuStandard.StandardCode);
}
