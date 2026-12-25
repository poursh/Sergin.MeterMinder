using Sergin.Dlms;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// How to talk to a device that dialled in, from the endpoint its connection was identified with
/// (<see cref="ConnectorDeviceConfiguration"/>). A meter behind a gateway has no connection of its own, so it is never found here.
/// </summary>
internal sealed class ConnectorDeviceConfigurationProvider(IdentifiedDevices identified) : IDeviceConfigurationProvider
{
    /// <exception cref="InvalidOperationException">No connection was identified under <paramref name="deviceId"/>.</exception>
    public Task<DeviceConfiguration> GetConfig(string deviceId)
    {
        if (!identified.TryGet(deviceId, out DeviceEndpoint? endpoint))
        {
            throw new InvalidOperationException($"No connection is identified as meter '{deviceId}'.");
        }

        return Task.FromResult(ConnectorDeviceConfiguration.For(endpoint));
    }
}
