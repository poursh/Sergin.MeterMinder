using System.Globalization;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// What the listener knows of the device profiles: the Ready profile a push's system title names, the push counter it
/// accepts, and where a read is recorded. Registered as a singleton; every call stands alone.
/// </summary>
public interface IDeviceDirectory
{
    /// <summary>
    /// The Ready profile with this system title, with its effective keys (its own, else its model's defaults) and connection
    /// profile (its own, else its model's, else the default record), or null: no such profile, a Pending or retired one, keys
    /// that cannot be unprotected, or no connection profile anywhere. Also null for a device that is signed in to with a password,
    /// its own or its gateway's: a title kept from before is no longer its identity.
    /// </summary>
    Task<DeviceEndpoint?> FindReadyAsync(byte[] systemTitle, CancellationToken cancellationToken);

    /// <summary>
    /// The Ready profile with exactly this logical device name, when it signs in with a password and is under no gateway; null
    /// otherwise, by the same rules as <see cref="FindReadyAsync"/>.
    /// </summary>
    Task<DeviceEndpoint?> FindReadyByNameAsync(string logicalDeviceName, CancellationToken cancellationToken);

    /// <summary>
    /// The Ready profile with this id, by the same rules as <see cref="FindReadyAsync"/>; null when it is Pending or retired, or
    /// cannot be used. For a meter whose gateway is deleted or has no profile here, the endpoint still has its
    /// <see cref="DeviceEndpoint.Route"/>, with <see cref="GatewayRoute.IsGatewayKnown"/> false: it is never taken for a meter
    /// that connects itself. Its keys are empty when it has none, because that gateway signed in for it.
    /// </summary>
    Task<DeviceEndpoint?> FindByProfileAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>
    /// Whether this system title belongs to a live profile under a gateway, Ready or Pending. Such a device never identifies a
    /// connection. It is true also when the gateway itself has no profile here.
    /// </summary>
    Task<bool> IsBehindGatewayAsync(byte[] systemTitle, CancellationToken cancellationToken);

    /// <summary>Whether this live profile is under a gateway, Ready or Pending: then a connection of its own must not be used.</summary>
    Task<bool> IsBehindGatewayAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>Stores <paramref name="counter"/> as the profile's highest push counter if it is above it; false for a replay.</summary>
    Task<bool> TryAcceptPushCounterAsync(Guid profileId, uint counter, CancellationToken cancellationToken);

    /// <summary>
    /// The Ready meters under this gateway that were never read, or last read longer ago than <paramref name="age"/>, oldest first.
    /// Empty when the gateway has no live profile.
    /// </summary>
    Task<IReadOnlyList<GatewayMeterToRead>> ListMetersToReadAsync(Guid gatewayProfileId, TimeSpan age, CancellationToken cancellationToken);

    /// <summary>Records the read on the profile, which publishes <c>dc.device.read.v1</c>.</summary>
    Task RecordReadAsync(Guid profileId, DeviceReading reading, CancellationToken cancellationToken);

    /// <summary>
    /// Records the firmware text the meter answered (as read, not yet normalized) on the profile and when it was read. The
    /// profile publishes <c>dc.device.firmware-reported.v1</c> only when the text is new or changed.
    /// </summary>
    Task RecordFirmwareAsync(Guid profileId, string raw, DateTimeOffset readAtUtc, CancellationToken cancellationToken);
}

/// <summary>
/// Everything the listener needs to verify a meter's push and talk to it: the profile's name and keys in clear, and its
/// connection profile. Held in memory for the connection only; its keys and its password are never logged.
/// </summary>
/// <param name="IsGateway">The device's model is of the gateway kind, so it has no energy to read.</param>
/// <param name="MaxParallelAssociations">How many associations a gateway serves at once; a meter ignores it.</param>
/// <param name="Route">How to reach a meter behind a gateway; null for a device with a connection of its own.</param>
/// <param name="Password">
/// ASCII bytes. When set, the sign-in is by password and both keys are empty. With a <paramref name="Route"/> the sign-in is the
/// gateway's: the password and <paramref name="ClientSap"/> are the gateway's too.
/// </param>
/// <param name="ClockTimeZone">The zone of the meter's local time, from its own connection profile; null sends and takes UTC.</param>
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
    string FirmwareObis,
    bool IsGateway = false,
    int MaxParallelAssociations = 1,
    GatewayRoute? Route = null,
    byte[]? Password = null,
    string? ClockTimeZone = null)
{
    /// <summary>The zone of <see cref="ClockTimeZone"/>, or null when it names none. False when this machine does not know the one it names.</summary>
    public bool TryGetClockZone(out TimeZoneInfo? zone)
    {
        zone = null;

        return ClockTimeZone is null || TimeZoneInfo.TryFindSystemTimeZoneById(ClockTimeZone, out zone);
    }

    // The compiler's printer would list the key bytes' type only, but a record's ToString is too easy to log: name the meter alone.
    public override string ToString()
        => string.Create(CultureInfo.InvariantCulture, $"DeviceEndpoint {{ ProfileId = {ProfileId}, LogicalDeviceName = {LogicalDeviceName} }}");
}

/// <summary>A meter behind a gateway whose read is due, with its name and its address there as they were when it was listed.</summary>
public sealed record GatewayMeterToRead(Guid ProfileId, string LogicalDeviceName, byte NetworkId, byte[] PhysicalAddress);

/// <summary>Where a meter behind a gateway (DCU) is reached: the gateway's connection, and the meter's address on its network.</summary>
/// <param name="GatewayName">
/// The gateway's logical device name, which its connection is registered under. Empty when the gateway has no live profile or
/// no name here, so no connection can be its own.
/// </param>
public sealed record GatewayRoute(string GatewayName, byte NetworkId, byte[] PhysicalAddress)
{
    public bool IsGatewayKnown => GatewayName.Length > 0;
}
