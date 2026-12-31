namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

/// <summary>
/// The text keys the device profile's own errors name in their metadata (<c>ErrorText.Of</c>). The domain cannot see the
/// declarations in <c>.Application.Configurations</c>, so each key is written here once and declared there
/// (<c>DeviceProfileTexts</c>).
/// </summary>
public static class DeviceProfileErrorKeys
{
    /// <summary>A text that is not a physical address of 1 to 32 bytes in hex.</summary>
    public const string GatewayAddressFormat = "device-communication.device-profiles.errors.gateway-address-format";
}
