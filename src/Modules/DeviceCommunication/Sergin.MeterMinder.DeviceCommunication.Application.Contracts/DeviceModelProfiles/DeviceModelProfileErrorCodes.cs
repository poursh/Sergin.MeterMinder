namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles;

/// <summary>The codes a device model profile query is refused with, beyond the answers every query gives.</summary>
public static class DeviceModelProfileErrorCodes
{
    /// <summary>The model has no live model profile.</summary>
    public const string NotOpened = "DeviceModelProfiles.NotOpened";
}
