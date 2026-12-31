using Microsoft.Extensions.Logging;
using Sergin.Dlms.Connections;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// Registers a device as online once it is identified, and has <see cref="MeterReader"/> read it. The connection stays open
/// whether it could be read or not. A gateway takes requests, its own and its meters', only once that read has ended.
/// </summary>
internal sealed partial class FirstContactReader(
    IdentifiedDevices identified,
    OnlineDevices online,
    MeterReader reader,
    IDateTimeProvider clock,
    ILogger<FirstContactReader> logger) : IDeviceConnectedHandler
{
    public async Task OnConnectedAsync(DeviceConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var connectedAtUtc = DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc);
        string id = connection.DeviceId;

        // Looked up first: a gateway must never be listed as a direct device, not even for a moment.
        bool known = identified.TryGet(id, out DeviceEndpoint? endpoint);
        online.Connected(connection, connectedAtUtc, isGateway: endpoint is { IsGateway: true }, endpoint?.ProfileId);

        if (!known || endpoint is null)
        {
            online.Failed(id, MeterReader.Step, $"No connection is identified as meter '{id}'.");
            LogNotIdentified(logger, id);
            return;
        }

        // On the connection this handler was given, never one looked up by name: a meter that redials during
        // its first read would otherwise get two associations on one socket.
        await reader.ReadAsync(endpoint, connection, connectedAtUtc, cancellationToken);

        // Whether it could be read or not, as a meter takes requests after a failed read too.
        if (endpoint.IsGateway)
        {
            online.OpenSlots(connection, endpoint.MaxParallelAssociations);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No connection is identified as meter {LogicalDeviceName}; it is not read.")]
    private static partial void LogNotIdentified(ILogger logger, string logicalDeviceName);
}
