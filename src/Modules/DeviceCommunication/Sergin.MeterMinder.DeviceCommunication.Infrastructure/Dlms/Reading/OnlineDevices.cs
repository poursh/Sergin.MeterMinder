using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using Sergin.Dlms.Connections;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// The meters connected to this Connector, their last first-contact reading and any failure. In memory only;
/// published as the <c>device-communication.devices.online</c> gauge and logged when the count changes.
/// </summary>
public sealed partial class OnlineDevices : IDisposable
{
    public const string MeterName = "Sergin.MeterMinder.DeviceCommunication";

    private readonly ConcurrentDictionary<string, Open> connections = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DeviceReading> readings = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DeviceFailure> failures = new(StringComparer.Ordinal);
    private readonly Meter meter = new(MeterName);
    private readonly ILogger<OnlineDevices> logger;
    private int lastLoggedCount = -1;

    public OnlineDevices(ILogger<OnlineDevices> logger)
    {
        this.logger = logger;
        meter.CreateObservableGauge("device-communication.devices.online", () => OnlineCount, description: "Devices with an open connection to this Connector.");
    }

    public int OnlineCount => connections.Values.Count(open => open.Connection.IsConnected);

    /// <summary>The logical device names whose connection is open, gateways included.</summary>
    public IReadOnlyCollection<string> ConnectedNames => [.. connections.Where(pair => pair.Value.Connection.IsConnected).Select(pair => pair.Key)];

    /// <summary>
    /// The meter's connection and when it started, only while it is open; false for an unknown meter or one that hung up.
    /// </summary>
    public bool TryGetConnected(string logicalDeviceName, [NotNullWhen(true)] out DeviceConnection? connection, out DateTime connectedAtUtc)
    {
        if (connections.TryGetValue(logicalDeviceName, out Open? found) && found.Connection.IsConnected)
        {
            connection = found.Connection;
            connectedAtUtc = found.ConnectedAtUtc;
            return true;
        }

        connection = null;
        connectedAtUtc = default;
        return false;
    }

    public IReadOnlyCollection<DeviceReading> LastReadings => [.. readings.Values];

    public IReadOnlyCollection<DeviceFailure> Failures => [.. failures.Values];

    /// <summary>Raised when a device has connected, on the listener's thread: a handler must not wait.</summary>
    internal event EventHandler? ConnectionOpened;

    /// <summary>The devices whose own connection is open, gateways included, by their profile.</summary>
    internal IReadOnlyCollection<ConnectedDevice> ConnectedDevices =>
    [
        .. connections.Values.Where(open => open.ProfileId is not null && open.Connection.IsConnected)
            .Select(open => new ConnectedDevice(open.ProfileId!.Value, open.StartedAt)),
    ];

    /// <summary>Raised when a gateway starts to take requests, on the thread that read it.</summary>
    internal event EventHandler? SlotsOpened;

    /// <summary>The names of the open connections that are no gateway's.</summary>
    internal IReadOnlyCollection<string> DirectNames =>
        [.. connections.Where(pair => !pair.Value.IsGateway && pair.Value.Connection.IsConnected).Select(pair => pair.Key)];

    /// <summary>The gateways whose connection is open.</summary>
    internal IReadOnlyCollection<OnlineGateway> Gateways =>
    [
        .. connections.Where(pair => pair.Value.IsGateway && pair.Value.Connection.IsConnected)
            .Select(pair => new OnlineGateway(pair.Key, pair.Value.Connection, pair.Value.ConnectedAtUtc, pair.Value.Slots)),
    ];

    /// <summary>
    /// Registers an open connection in place of the device's earlier one. A gateway's serves no request until
    /// <see cref="OpenSlots"/>.
    /// </summary>
    /// <param name="profileId">The device's profile; null when the connection is identified as none.</param>
    public void Connected(DeviceConnection connection, DateTime connectedAtUtc, bool isGateway = false, Guid? profileId = null)
    {
        ArgumentNullException.ThrowIfNull(connection);

        connections[connection.DeviceId] = new Open(connection, connectedAtUtc, Stopwatch.GetTimestamp(), isGateway, Slots: null, profileId);
        LogCountIfChanged();
        ConnectionOpened?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Lets requests through a gateway's connection, up to <paramref name="capacity"/> at once, now that its own first read has
    /// ended. Does nothing when the gateway has another connection meanwhile: that one gets its own slots.
    /// </summary>
    internal void OpenSlots(DeviceConnection connection, int capacity)
    {
        if (connections.TryGetValue(connection.DeviceId, out Open? open) && open.IsGateway && open.Slots is null
            && ReferenceEquals(open.Connection, connection)
            && connections.TryUpdate(connection.DeviceId, open with { Slots = new GatewaySlots(capacity) }, open))
        {
            SlotsOpened?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Read(DeviceReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        readings[reading.LogicalDeviceName] = reading;
        failures.TryRemove(reading.LogicalDeviceName, out _);
        LogCountIfChanged();
    }

    public void Failed(string logicalDeviceName, string step, string error)
    {
        failures[logicalDeviceName] = new DeviceFailure(logicalDeviceName, step, error);
        LogCountIfChanged();
    }

    private void LogCountIfChanged()
    {
        int count = OnlineCount;
        if (Interlocked.Exchange(ref lastLoggedCount, count) != count)
        {
            LogOnline(logger, count);
        }
    }

    public void Dispose() => meter.Dispose();

    private sealed record Open(DeviceConnection Connection, DateTime ConnectedAtUtc, long StartedAt, bool IsGateway, GatewaySlots? Slots, Guid? ProfileId);

    /// <summary>One open connection of a gateway.</summary>
    /// <param name="Slots">This connection's own slots; null until the gateway's first read on it has ended.</param>
    internal sealed record OnlineGateway(string Name, DeviceConnection Connection, DateTime ConnectedAtUtc, GatewaySlots? Slots);

    [LoggerMessage(Level = LogLevel.Information, Message = "Devices online: {Count}")]
    private static partial void LogOnline(ILogger logger, int count);
}
