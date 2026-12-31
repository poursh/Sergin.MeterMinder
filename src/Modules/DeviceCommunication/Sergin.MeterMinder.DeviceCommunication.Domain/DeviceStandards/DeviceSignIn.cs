namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

/// <summary>What the Connector signs in to a device with: the three meter keys, or one password.</summary>
public enum DeviceSignIn
{
    Keys,

    /// <summary>One password (LLS). A gateway that signs in so also signs in for the meters behind it, which then need no keys here.</summary>
    Password,
}
