using Microsoft.Extensions.Options;
using Sergin.Dlms;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;

namespace Sergin.MeterMinder.Hosts.Connector.Identification;

/// <summary>
/// How to talk to a meter: wrapper framing to logical device 1 as the management client, HLS-GMAC with the shared
/// key set. The client counter starts above the meter's, read through the public client (FID2 §17.4.3).
/// No connection address: the meter dialled in, so its connection is the one it registered.
/// </summary>
internal sealed class ConnectorDeviceConfigurationProvider(IOptions<ConnectorOptions> options) : IDeviceConfigurationProvider
{
    private const byte ManagementClient = 1;
    private const byte ManagementLogicalDevice = 1;
    private const string ReceiveFrameCounterUnicast = "0-0:43.1.0*255";

    public Task<DeviceConfiguration> GetConfig(string deviceId)
    {
        ConnectorOptions settings = options.Value;

        return Task.FromResult(new DeviceConfiguration(settings.ClientSystemTitle)
        {
            DeviceId = deviceId,
            WrapperSettings = new WrapperSettings { SourceAddress = ManagementClient, DestinationAddress = ManagementLogicalDevice },
            HightLevelSecuritySettings = new HightLevelSecuritySettings
            {
                AuthenticationMethod = HightLevelAuthenticationMethod.HighGMAC,
                AuthenticationKey = settings.AuthenticationKey,
                EncryptionKey = settings.EncryptionKey,
                InvocationCounterObjectId = ReceiveFrameCounterUnicast,
            },
        });
    }
}
