using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;

/// <summary>The permissions the DeviceProfile aggregate owns. Profiles are global, so a holder on any scope passes.</summary>
public static class DeviceProfilePermissions
{
    public static PermissionDefinition Read { get; } = PermissionDefinition.Create("permission.cn.devices.read", "View device profiles");

    public static PermissionDefinition Update { get; } =
        PermissionDefinition.Create("permission.cn.devices.update", "Name devices, choose their settings and open missing profiles");

    public static PermissionDefinition Keys { get; } = PermissionDefinition.Create("permission.cn.devices.keys", "Set device keys");
}
