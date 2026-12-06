using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles;

/// <summary>The permissions the MeterProfile aggregate owns. Profiles are global, so a holder on any scope passes.</summary>
public static class MeterProfilePermissions
{
    public static PermissionDefinition Read { get; } = PermissionDefinition.Create("permission.cn.meters.read", "View meter profiles");

    public static PermissionDefinition Update { get; } =
        PermissionDefinition.Create("permission.cn.meters.update", "Name meters, choose their settings and open missing profiles");

    public static PermissionDefinition Keys { get; } = PermissionDefinition.Create("permission.cn.meters.keys", "Set meter keys");
}
