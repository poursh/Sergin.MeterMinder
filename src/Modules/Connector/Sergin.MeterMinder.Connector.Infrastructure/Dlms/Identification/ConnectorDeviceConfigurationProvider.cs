using Sergin.Dlms;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// How to talk to a meter, from the endpoint its connection was identified with: wrapper framing to logical device 1 as the
/// settings' client SAP, the settings' client system title, HLS-GMAC with the profile's keys. The client counter starts above
/// the meter's, read through the public client (FID2 §17.4.3). No connection address: the meter dialled in, so its
/// connection is the one it registered.
/// </summary>
internal sealed class ConnectorDeviceConfigurationProvider(IdentifiedDevices identified) : IDeviceConfigurationProvider
{
    private const byte ManagementLogicalDevice = 1;
    private const string ReceiveFrameCounterUnicast = "0-0:43.1.0*255";

    /// <exception cref="InvalidOperationException">No connection was identified under <paramref name="deviceId"/>.</exception>
    public Task<DeviceConfiguration> GetConfig(string deviceId)
    {
        if (!identified.TryGet(deviceId, out DeviceEndpoint? endpoint))
        {
            throw new InvalidOperationException($"No connection is identified as meter '{deviceId}'.");
        }

        return Task.FromResult(new DeviceConfiguration(endpoint.ClientSystemTitle)
        {
            DeviceId = deviceId,
            WrapperSettings = new WrapperSettings { SourceAddress = checked((byte)endpoint.ClientSap), DestinationAddress = ManagementLogicalDevice },
            HightLevelSecuritySettings = new HightLevelSecuritySettings
            {
                AuthenticationMethod = HightLevelAuthenticationMethod.HighGMAC,
                AuthenticationKey = Convert.ToHexString(endpoint.AuthenticationKey),
                EncryptionKey = Convert.ToHexString(endpoint.EncryptionKey),
                InvocationCounterObjectId = ReceiveFrameCounterUnicast,
            },
        });
    }
}
