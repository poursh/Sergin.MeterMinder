using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate;

/// <summary>The permissions the ConnectionSettings aggregate owns. The records are global, so a holder on any scope passes.</summary>
public static class ConnectionSettingsPermissions
{
    public static PermissionDefinition Read { get; } = PermissionDefinition.Create("permission.cn.settings.read", "View connection settings");

    public static PermissionDefinition Manage { get; } = PermissionDefinition.Create("permission.cn.settings.manage", "Create, edit and delete connection settings");
}
