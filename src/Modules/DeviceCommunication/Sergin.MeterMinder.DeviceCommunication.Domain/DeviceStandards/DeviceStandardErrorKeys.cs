namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

/// <summary>
/// The text keys the device standards' validation errors name in their metadata (<c>ErrorText.Of</c>). The domain cannot see
/// the declarations in <c>.Application.Configurations</c>, so each key is written here once and declared there
/// (<c>DeviceProfileTexts</c>).
/// </summary>
public static class DeviceStandardErrorKeys
{
    /// <summary>A name the standard does not accept.</summary>
    public const string NameInvalid = "device-communication.device-profiles.errors.name-invalid-for-standard";

    /// <summary>A standard that does not derive the system title was given none.</summary>
    public const string SystemTitleRequired = "device-communication.device-profiles.errors.system-title-required";
}
