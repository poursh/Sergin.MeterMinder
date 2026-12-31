namespace Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

/// <summary>
/// A device whose own socket is open at a Connector, written by that Connector for the pages to show. A row counts only while
/// <see cref="LastSeenAtUtc"/> is less than 45 seconds old on the database's clock, so a Connector that died stops counting by
/// itself. A sign only: requests are routed by the Connector's own list. Its own table, since a column on the profile would move
/// that record's row version at every renewal.
/// </summary>
public sealed class DevicePresence
{
    public Guid DeviceProfileId { get; init; }

    /// <summary>The Connector process that holds the socket.</summary>
    public string Connector { get; init; } = string.Empty;

    public DateTime ConnectedAtUtc { get; init; }

    public DateTime LastSeenAtUtc { get; init; }
}
