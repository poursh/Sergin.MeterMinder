namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles;

/// <summary>The codes a device profile command is refused with, beyond the validation of its own fields.</summary>
public static class DeviceProfileErrorCodes
{
    /// <summary>The caller holds the command's right, but not on the current scope, the one the device is reached through.</summary>
    public const string NotPermittedOnScope = "DeviceProfiles.NotPermittedOnScope";
}
