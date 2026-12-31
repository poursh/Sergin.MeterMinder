namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

/// <summary>Why a Pending device profile is not Ready: the first rule of its standard it fails.</summary>
public enum DeviceProfilePendingReason
{
    NoName,
    NameInvalidForStandard,
    NoSystemTitle,
    SystemTitleInUse,
    KeyMissing,
    NoGatewayAddress,
    PasswordMissing,
}
