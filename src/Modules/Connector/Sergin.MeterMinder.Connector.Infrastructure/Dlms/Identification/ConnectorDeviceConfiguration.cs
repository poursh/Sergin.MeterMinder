using Sergin.Dlms;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// How to talk to a device, from its endpoint: wrapper framing to logical device 1 as the settings' client SAP, the settings'
/// client system title, HLS-GMAC with the profile's keys. The client counter starts above the meter's, read through the public
/// client (FID2 §17.4.3). No connection address: the device dialled in, so its connection is the one it registered. A meter
/// behind a gateway gets the gateway prefix on every request; its answers arrive only on a view of the gateway's connection
/// (<see cref="Sergin.Dlms.Connections.DeviceConnection.OpenGatewayView"/>).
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
            HightLevelSecuritySettings = new HightLevelSecuritySettings
            {
                AuthenticationMethod = HightLevelAuthenticationMethod.HighGMAC,
                AuthenticationKey = Convert.ToHexString(endpoint.AuthenticationKey),
                EncryptionKey = Convert.ToHexString(endpoint.EncryptionKey),
                InvocationCounterObjectId = ReceiveFrameCounterUnicast,
            },
        };

        if (endpoint.Route is { } route)
        {
            configuration.GatewaySettings = SettingsOf(route);
        }

        return configuration;
    }

    private static GatewaySettings SettingsOf(GatewayRoute route) => new()
    {
        DeviceId = route.GatewayName,
        GatewayNegotiatedProtocolSettings = new GatewayNegotiatedProtocolSettings
        {
            NetworkId = route.NetworkId,
            PhysicalAddress = Convert.ToHexString(route.PhysicalAddress),
        },
    };
}
