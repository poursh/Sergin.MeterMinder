using Sergin.Dlms.Connections;
using Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>Sends one COSEM request on a meter's open connection. A test registers its own before <c>AddConnectorListener</c>.</summary>
internal interface ICosemRequestSender
{
    Task<CosemSendResult> SendAsync(DeviceConnection connection, CosemWork work, CancellationToken cancellationToken);
}
