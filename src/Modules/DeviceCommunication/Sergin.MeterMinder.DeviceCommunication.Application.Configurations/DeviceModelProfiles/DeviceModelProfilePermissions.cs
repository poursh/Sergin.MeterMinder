using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;

/// <summary>The permissions the DeviceModelProfile aggregate owns. The records are global, so a holder on any scope passes.</summary>
public static class DeviceModelProfilePermissions
{
    public static PermissionDefinition Read { get; } =
        PermissionDefinition.Create("permission.dc.device-model-profiles.read", "View device model profiles");

    public static PermissionDefinition Update { get; } =
        PermissionDefinition.Create("permission.dc.device-model-profiles.update", "Choose device models' standard and connection profile");

    public static PermissionDefinition Keys { get; } =
        PermissionDefinition.Create("permission.dc.device-model-profiles.keys", "Set device models' default keys");
}
