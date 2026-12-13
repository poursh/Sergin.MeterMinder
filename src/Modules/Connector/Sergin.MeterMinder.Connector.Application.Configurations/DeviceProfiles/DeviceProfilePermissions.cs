using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;

/// <summary>The permissions the DeviceProfile aggregate owns. Profiles are global, so a holder on any scope passes.</summary>
public static class DeviceProfilePermissions
{
    public static PermissionDefinition Read { get; } = PermissionDefinition.Create("permission.cn.devices.read", "View device profiles");

    public static PermissionDefinition Update { get; } =
        PermissionDefinition.Create("permission.cn.devices.update", "Name devices, choose their settings and open missing profiles");

    public static PermissionDefinition Keys { get; } = PermissionDefinition.Create("permission.cn.devices.keys", "Set device keys");

    /// <summary>Read a meter's COSEM objects from its standard's catalog. The caller also needs DeviceManagement's device read.</summary>
    public static PermissionDefinition CosemRead { get; } =
        PermissionDefinition.Create("permission.cn.devices.cosem-read", "Read COSEM objects from meters");

    /// <summary>Set COSEM objects and call methods from the standard's catalog (clock, disconnect control).</summary>
    public static PermissionDefinition CosemWrite { get; } =
        PermissionDefinition.Create("permission.cn.devices.cosem-write", "Set COSEM objects and call methods on meters");

    /// <summary>Send any COSEM Get, Set or Action request, by class id, OBIS code and index. Meant for engineers.</summary>
    public static PermissionDefinition CosemFreeForm { get; } =
        PermissionDefinition.Create("permission.cn.devices.cosem-free-form", "Send free-form COSEM requests to meters");
}
