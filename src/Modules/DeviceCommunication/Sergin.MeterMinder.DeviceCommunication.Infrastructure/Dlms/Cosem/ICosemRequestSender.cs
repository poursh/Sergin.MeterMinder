using Sergin.Dlms.Connections;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>Sends one COSEM request on a meter's open connection. A test registers its own before <c>AddConnectorListener</c>.</summary>
internal interface ICosemRequestSender
{
    /// <param name="connection">
    /// The device's own connection, or its gateway's when <paramref name="behindGateway"/> is given: the sender opens the meter's
    /// view of it.
    /// </param>
    /// <param name="behindGateway">The meter as it is reached through its gateway, with its route; null for a device on its own connection.</param>
    Task<CosemSendResult> SendAsync(DeviceConnection connection, CosemWork work, DeviceEndpoint? behindGateway, CancellationToken cancellationToken);
}
