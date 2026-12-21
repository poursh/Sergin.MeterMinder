using System.Globalization;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// What the listener knows of the device profiles: the Ready profile a push's system title names, the push counter it
/// accepts, and where a read is recorded. Registered as a singleton; every call stands alone.
/// </summary>
public interface IDeviceDirectory
{
    /// <summary>
    /// The Ready profile with this system title, with its effective keys (its own, else its model's defaults) and connection
    /// profile (its own, else its model's, else the default record), or null: no such profile, a Pending or retired one, keys
    /// that cannot be unprotected, or no connection profile anywhere.
    /// </summary>
    Task<DeviceEndpoint?> FindReadyAsync(byte[] systemTitle, CancellationToken cancellationToken);

    /// <summary>Stores <paramref name="counter"/> as the profile's highest push counter if it is above it; false for a replay.</summary>
    Task<bool> TryAcceptPushCounterAsync(Guid profileId, uint counter, CancellationToken cancellationToken);

    /// <summary>Records the read on the profile, which publishes <c>cn.device.read.v1</c>.</summary>
    Task RecordReadAsync(Guid profileId, DeviceReading reading, CancellationToken cancellationToken);

    /// <summary>
    /// Records the firmware text the meter answered (as read, not yet normalized) on the profile and when it was read. The
    /// profile publishes <c>cn.device.firmware-reported.v1</c> only when the text is new or changed.
    /// </summary>
    Task RecordFirmwareAsync(Guid profileId, string raw, DateTimeOffset readAtUtc, CancellationToken cancellationToken);
}

/// <summary>
/// Everything the listener needs to verify a meter's push and talk to it: the profile's name and keys in clear, and its
/// connection profile. Held in memory for the connection only; its keys are never logged.
/// </summary>
public sealed record DeviceEndpoint(
    Guid ProfileId,
    string LogicalDeviceName,
    byte[] EncryptionKey,
    byte[] AuthenticationKey,
    ushort ClientSap,
    string ClientSystemTitle,
    byte SecurityPolicy,
    TimeSpan IdentificationTimeout,
    TimeSpan ResponseTimeout,
    ushort MaxPduSize,
    string FirmwareObis)
{
    // The compiler's printer would list the key bytes' type only, but a record's ToString is too easy to log: name the meter alone.
    public override string ToString()
        => string.Create(CultureInfo.InvariantCulture, $"DeviceEndpoint {{ ProfileId = {ProfileId}, LogicalDeviceName = {LogicalDeviceName} }}");
}
