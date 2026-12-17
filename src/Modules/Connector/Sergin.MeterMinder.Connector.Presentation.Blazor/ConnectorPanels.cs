using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor;

/// <summary>
/// The panels the Connector adds to DeviceManagement's detail pages, found by the assembly scan that finds view
/// configurations: the Connection panel on a device's page.
/// </summary>
internal sealed class ConnectorPanels : IDetailPanelConfiguration
{
    public void Configure(DetailPanelBuilder panels) =>
        panels.For(DeviceManagementPanelKeys.Device).Add<DeviceConnectionPanel>(order: 100);
}
