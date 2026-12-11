using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Presentation.Blazor.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles;
using Sergin.SharedKernel.Modules;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor;

/// <summary>The module's drawer group and entries, each also named so a page can build its breadcrumb from it.</summary>
public static class ConnectorNavigation
{
    public static SerginNavGroup Group { get; } = new(ConnectorUiTexts.MenuTitle, Icons.Material.Filled.Cable, Order: 110);

    public static SerginNavItem ConnectionProfile { get; } = new(
        ConnectionProfileUiTexts.Title,
        "/cn/connection-profiles",
        Icons.Material.Filled.SettingsEthernet,
        Order: 100,
        RequiredPermission: ConnectionProfilePermissions.Read);

    public static SerginNavItem DeviceProfiles { get; } = new(
        DeviceProfileUiTexts.Title,
        "/cn/device-profiles",
        Icons.Material.Filled.ElectricMeter,
        Order: 110,
        RequiredPermission: DeviceProfilePermissions.Read);

    public static SerginNavItem DeviceModelProfiles { get; } = new(
        DeviceModelProfileUiTexts.Title,
        "/cn/device-model-profiles",
        Icons.Material.Filled.Category,
        Order: 120,
        RequiredPermission: DeviceModelProfilePermissions.Read);

    public static IReadOnlyCollection<SerginNavItem> Items { get; } = [ConnectionProfile, DeviceProfiles, DeviceModelProfiles];
}
