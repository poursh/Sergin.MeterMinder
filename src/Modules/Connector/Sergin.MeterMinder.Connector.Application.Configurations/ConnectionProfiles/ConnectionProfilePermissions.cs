using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles;

/// <summary>The permissions the ConnectionProfile aggregate owns. The records are global, so a holder on any scope passes.</summary>
public static class ConnectionProfilePermissions
{
    public static PermissionDefinition Read { get; } = PermissionDefinition.Create("permission.cn.connection-profiles.read", "View connection profiles");

    public static PermissionDefinition Manage { get; } = PermissionDefinition.Create("permission.cn.connection-profiles.manage", "Create, edit and delete connection profiles");
}
