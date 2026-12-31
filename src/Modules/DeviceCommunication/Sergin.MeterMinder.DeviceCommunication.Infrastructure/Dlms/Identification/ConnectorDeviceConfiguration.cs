using Sergin.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// How to talk to a device, from its endpoint: wrapper framing to logical device 1 as the settings' client SAP, the settings'
/// client system title, HLS-GMAC with the profile's keys. The client counter starts above the meter's, read through the public
/// client (FID2 §17.4.3). An endpoint with a password signs in with that instead (LLS), unencrypted.
/// No connection address: the device dialled in, so its connection is the one it registered. A meter
/// behind a gateway gets the gateway prefix on every request; its answers arrive only on a view of the gateway's connection
/// (<see cref="Sergin.Dlms.Connections.DeviceConnection.OpenGatewayView"/>). With a password only its requests get the prefix: the
/// sign-in and the release are its gateway's.
/// </summary>
internal static class ConnectorDeviceConfiguration
{
    private const byte ManagementLogicalDevice = 1;
    private const string ReceiveFrameCounterUnicast = "0-0:43.1.0*255";

    public static DeviceConfiguration For(DeviceEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        var configuration = new DeviceConfiguration(endpoint.ClientSystemTitle)
        {
            DeviceId = endpoint.LogicalDeviceName,
            WrapperSettings = new WrapperSettings { SourceAddress = checked((byte)endpoint.ClientSap), DestinationAddress = ManagementLogicalDevice },
        };

        if (endpoint.Password is { } password)
        {
            configuration.LowLevelSecuritySettings = new LowLevelSecuritySettings { PullPassword = Convert.ToHexString(password) };

            // A DCU and its meters share one sign-in, so a failed request must not leave it open for the next.
            configuration.ReleaseAfterFailure = true;
        }
        else
        {
            configuration.HightLevelSecuritySettings = new HightLevelSecuritySettings
            {
                AuthenticationMethod = HightLevelAuthenticationMethod.HighGMAC,
                AuthenticationKey = Convert.ToHexString(endpoint.AuthenticationKey),
                EncryptionKey = Convert.ToHexString(endpoint.EncryptionKey),
                InvocationCounterObjectId = ReceiveFrameCounterUnicast,
            };
        }

        if (endpoint.Route is { } route)
        {
            configuration.GatewaySettings = SettingsOf(route, signInAtGateway: endpoint.Password is not null);
        }

        return configuration;
    }

    private static GatewaySettings SettingsOf(GatewayRoute route, bool signInAtGateway) => new()
    {
        DeviceId = route.GatewayName,
        SignInAtGateway = signInAtGateway,
        GatewayNegotiatedProtocolSettings = new GatewayNegotiatedProtocolSettings
        {
            NetworkId = route.NetworkId,
            PhysicalAddress = Convert.ToHexString(route.PhysicalAddress),
        },
    };
}
