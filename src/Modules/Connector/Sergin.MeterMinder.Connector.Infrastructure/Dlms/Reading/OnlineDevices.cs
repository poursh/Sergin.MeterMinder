using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using Sergin.Dlms.Connections;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// The meters connected to this Connector, their last first-contact reading and any failure. In memory only;
/// published as the <c>connector.devices.online</c> gauge and logged when the count changes.
/// </summary>
public sealed partial class OnlineDevices : IDisposable
{
    public const string MeterName = "Sergin.MeterMinder.Connector";

    private readonly ConcurrentDictionary<string, DeviceConnection> connections = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DeviceReading> readings = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DeviceFailure> failures = new(StringComparer.Ordinal);
    private readonly Meter meter = new(MeterName);
    private readonly ILogger<OnlineDevices> logger;
    private int lastLoggedCount = -1;

    public OnlineDevices(ILogger<OnlineDevices> logger)
    {
        this.logger = logger;
        meter.CreateObservableGauge("connector.devices.online", () => OnlineCount, description: "Devices with an open connection to this Connector.");
    }

    public int OnlineCount => connections.Values.Count(connection => connection.IsConnected);

    /// <summary>The logical device names whose connection is open.</summary>
    public IReadOnlyCollection<string> ConnectedNames => [.. connections.Where(pair => pair.Value.IsConnected).Select(pair => pair.Key)];

    /// <summary>The meter's connection, only while it is open; false for an unknown meter or one that hung up.</summary>
    public bool TryGetConnected(string logicalDeviceName, [NotNullWhen(true)] out DeviceConnection? connection)
    {
        if (connections.TryGetValue(logicalDeviceName, out DeviceConnection? found) && found.IsConnected)
        {
            connection = found;
            return true;
        }

        connection = null;
        return false;
    }

    public IReadOnlyCollection<DeviceReading> LastReadings => [.. readings.Values];

    public IReadOnlyCollection<DeviceFailure> Failures => [.. failures.Values];

    public void Connected(DeviceConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        connections[connection.DeviceId] = connection;
        LogCountIfChanged();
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Devices online: {Count}")]
    private static partial void LogOnline(ILogger logger, int count);
}
