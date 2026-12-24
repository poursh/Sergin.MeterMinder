using Microsoft.Extensions.Logging;
using Sergin.Dlms.Connections;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// Registers a device as online once it is identified, and has <see cref="MeterReader"/> read it. The connection stays open
/// whether it could be read or not.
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
        online.Connected(connection, connectedAtUtc);

        if (!identified.TryGet(id, out DeviceEndpoint? endpoint))
        {
            online.Failed(id, MeterReader.Step, $"No connection is identified as meter '{id}'.");
            LogNotIdentified(logger, id);
            return;
        }

        // On the connection this handler was given, never one looked up by name: a meter that redials during
        // its first read would otherwise get two associations on one socket.
        await reader.ReadAsync(endpoint, connection, connectedAtUtc, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No connection is identified as meter {LogicalDeviceName}; it is not read.")]
    private static partial void LogNotIdentified(ILogger logger, string logicalDeviceName);
}
