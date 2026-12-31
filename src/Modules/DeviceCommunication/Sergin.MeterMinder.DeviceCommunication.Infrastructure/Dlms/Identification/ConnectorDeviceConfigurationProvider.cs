using Sergin.Dlms;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// How to talk to a device that dialled in, from the endpoint its connection was identified with
/// (<see cref="ConnectorDeviceConfiguration"/>). A meter behind a gateway has no connection of its own, so it is never found here.
/// A device that signs in with a password is looked up again each time: its login proved nothing about the password, so one that is
/// corrected must work on the connection it already has.
/// </summary>
internal sealed class ConnectorDeviceConfigurationProvider(IdentifiedDevices identified, IDeviceDirectory directory) : IDeviceConfigurationProvider
{
    /// <returns>Null, which the library takes for "no configuration", when the profile can no longer be signed in to with a password.</returns>
    /// <exception cref="InvalidOperationException">No connection was identified under <paramref name="deviceId"/>.</exception>
    public async Task<DeviceConfiguration> GetConfig(string deviceId)
    {
        if (!identified.TryGet(deviceId, out DeviceEndpoint? endpoint))
        {
            throw new InvalidOperationException($"No connection is identified as meter '{deviceId}'.");
        }

        if (endpoint.Password is not null)
        {
            if (await directory.FindByProfileAsync(endpoint.ProfileId, CancellationToken.None) is not { Password: not null, Route: null } current
                || current.LogicalDeviceName != deviceId)
            {
                return null!;
            }

            identified.Remember(current);
            endpoint = current;
        }

        return ConnectorDeviceConfiguration.For(endpoint);
    }
}
