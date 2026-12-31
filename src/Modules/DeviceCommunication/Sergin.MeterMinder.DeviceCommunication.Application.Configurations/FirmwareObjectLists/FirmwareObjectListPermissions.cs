using Sergin.SharedKernel.Domain.Securities;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;

/// <summary>
/// The permission the FirmwareObjectList aggregate owns. The lists are global, so a holder on any scope passes. Reading a list
/// takes the device model profiles' read right.
/// </summary>
public static class FirmwareObjectListPermissions
{
    public static PermissionDefinition Update { get; } =
        PermissionDefinition.Create("permission.dc.firmware-object-lists.update", "Edit firmware object lists");
}
