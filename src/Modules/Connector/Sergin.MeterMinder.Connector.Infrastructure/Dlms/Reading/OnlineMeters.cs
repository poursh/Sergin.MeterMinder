using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using Sergin.Dlms.Connections;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// The meters connected to this Connector, their last first-contact reading and any failure. In memory only;
/// published as the <c>connector.meters.online</c> gauge and logged when the count changes.
/// </summary>
public sealed partial class OnlineMeters : IDisposable
{
    public const string MeterName = "Sergin.MeterMinder.Connector";

    private readonly ConcurrentDictionary<string, DeviceConnection> connections = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, MeterReading> readings = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, MeterFailure> failures = new(StringComparer.Ordinal);
    private readonly Meter meter = new(MeterName);
    private readonly ILogger<OnlineMeters> logger;
    private int lastLoggedCount = -1;

    public OnlineMeters(ILogger<OnlineMeters> logger)
    {
        this.logger = logger;
        meter.CreateObservableGauge("connector.meters.online", () => OnlineCount, description: "Meters with an open connection to this Connector.");
    }

    public int OnlineCount => connections.Values.Count(connection => connection.IsConnected);

    public IReadOnlyCollection<MeterReading> LastReadings => [.. readings.Values];

    public IReadOnlyCollection<MeterFailure> Failures => [.. failures.Values];

    public void Connected(DeviceConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        connections[connection.DeviceId] = connection;
        LogCountIfChanged();
    }

    public void Read(MeterReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        readings[reading.LogicalDeviceName] = reading;
        failures.TryRemove(reading.LogicalDeviceName, out _);
        LogCountIfChanged();
    }

    public void Failed(string logicalDeviceName, string step, string error)
    {
        failures[logicalDeviceName] = new MeterFailure(logicalDeviceName, step, error);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Meters online: {Count}")]
    private static partial void LogOnline(ILogger logger, int count);
}
