namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;

/// <summary>The codes a device profile command is refused with, beyond the validation of its own fields.</summary>
public static class DeviceProfileErrorCodes
{
    /// <summary>The caller holds the command's right, but not on the current scope, the one the device is reached through.</summary>
    public const string NotPermittedOnScope = "DeviceProfiles.NotPermittedOnScope";

    /// <summary>The device is in the caller's reach but no live profile has been opened for it.</summary>
    public const string NotOpened = "DeviceProfiles.NotOpened";
}
