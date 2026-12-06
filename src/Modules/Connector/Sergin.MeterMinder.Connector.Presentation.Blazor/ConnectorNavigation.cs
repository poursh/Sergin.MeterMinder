using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Presentation.Blazor.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Modules;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor;

/// <summary>The module's drawer group and entries, each also named so a page can build its breadcrumb from it.</summary>
public static class ConnectorNavigation
{
    public static SerginNavGroup Group { get; } = new(ConnectorUiTexts.MenuTitle, Icons.Material.Filled.Cable, Order: 110);

    public static SerginNavItem ConnectionSettings { get; } = new(
        ConnectionSettingsUiTexts.Title,
        "/cn/connection-settings",
        Icons.Material.Filled.SettingsEthernet,
        Order: 100,
        RequiredPermission: ConnectionSettingsPermissions.Read);

    public static IReadOnlyCollection<SerginNavItem> Items { get; } = [ConnectionSettings];
}
