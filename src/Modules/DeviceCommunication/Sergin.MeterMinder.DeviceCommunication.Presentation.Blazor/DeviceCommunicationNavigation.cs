using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles;
using Sergin.SharedKernel.Modules;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor;

/// <summary>The module's drawer group and entries, each also named so a page can build its breadcrumb from it.</summary>
public static class DeviceCommunicationNavigation
{
    public static SerginNavGroup Group { get; } = new(DeviceCommunicationUiTexts.MenuTitle, Icons.Material.Filled.Cable, Order: 110);

    public static SerginNavItem ConnectionProfile { get; } = new(
        ConnectionProfileUiTexts.Title,
        "/dc/connection-profiles",
        Icons.Material.Filled.SettingsEthernet,
        Order: 100,
        RequiredPermission: ConnectionProfilePermissions.Read);

    public static SerginNavItem DeviceModelProfiles { get; } = new(
        DeviceModelProfileUiTexts.Title,
        "/dc/device-model-profiles",
        Icons.Material.Filled.Category,
        Order: 110,
        RequiredPermission: DeviceModelProfilePermissions.Read);

    public static SerginNavItem DeviceProfiles { get; } = new(
        DeviceProfileUiTexts.Title,
        "/dc/device-profiles",
        Icons.Material.Filled.ElectricMeter,
        Order: 120,
        RequiredPermission: DeviceProfilePermissions.Read);

    public static IReadOnlyCollection<SerginNavItem> Items { get; } = [ConnectionProfile, DeviceModelProfiles, DeviceProfiles];
}
