using Sergin.MeterMinder.DeviceManagement.Application.Contracts;
using Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;
using Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Manufacturers.DeviceModels.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor;

/// <summary>
/// The panels DeviceManagement adds to its own detail pages, found by the assembly scan that finds view configurations:
/// the Firmware versions panel on a device model's page and the Firmware panel on a device's page. Order 10 puts them
/// before the Connector's panels, which sit at order 100.
/// </summary>
internal sealed class DeviceManagementPanels : IDetailPanelConfiguration
{
    public void Configure(DetailPanelBuilder panels)
    {
        panels.For(DeviceManagementPanelKeys.Device).Add<DeviceFirmwarePanel>(order: 10);
        panels.For(DeviceManagementPanelKeys.DeviceModel).Add<FirmwareVersionsPanel>(order: 10);
    }
}
