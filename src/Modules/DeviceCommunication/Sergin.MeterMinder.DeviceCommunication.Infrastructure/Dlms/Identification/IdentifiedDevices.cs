using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// The endpoint each identified meter's connection was accepted with, by the logical device name the connection is
/// registered under. The identifier stores it; the configuration provider and the reader take it from here, so a connection
/// needs one lookup. A meter that redials replaces its entry with the endpoint of the new connection.
/// </summary>
public sealed class IdentifiedDevices
{
    private readonly ConcurrentDictionary<string, DeviceEndpoint> endpoints = new(StringComparer.Ordinal);

    public void Remember(DeviceEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        endpoints[endpoint.LogicalDeviceName] = endpoint;
    }

    public bool TryGet(string logicalDeviceName, [NotNullWhen(true)] out DeviceEndpoint? endpoint)
        => endpoints.TryGetValue(logicalDeviceName, out endpoint);
}
