using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles.Components;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor;

/// <summary>
/// The panels the Connector adds to DeviceManagement's detail pages, found by the assembly scan that finds view
/// configurations: the Connection panel on a device's page and on a device model's page.
/// </summary>
internal sealed class DeviceCommunicationPanels : IDetailPanelConfiguration
{
    public void Configure(DetailPanelBuilder panels)
    {
        panels.For(DeviceManagementPanelKeys.Device).Add<DeviceConnectionPanel>(order: 100);
        panels.For(DeviceManagementPanelKeys.DeviceModel).Add<DeviceModelConnectionPanel>(order: 100);
    }
}
