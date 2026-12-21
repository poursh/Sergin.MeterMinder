using System.Net.Sockets;
using Microsoft.Extensions.Logging;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// One simulated meter on one TCP connection: dials the Connector, pushes, then answers requests until the
/// connection closes. Redialling is the fleet's job. <paramref name="firmwareVersion"/> is the firmware it reports (null: none, so
/// a Get of the object is refused). <paramref name="objectListDiffers"/> gives it the other object list (see <see cref="SimulatedMeterServer"/>).
/// </summary>
public sealed partial class SimulatedMeter(
    MeterIdentity identity,
    MeterState state,
    MeterSecurity security,
    TimeProvider time,
    ILogger logger,
    string? firmwareVersion = SimulatedMeterServer.DefaultFirmwareVersion,
    bool objectListDiffers = false)
{
    private const int WrapperHeaderLength = 8;

    public MeterIdentity Identity => identity;

    public async Task RunAsync(string host, int port, CancellationToken cancellationToken)
    {
        // One DLMS server per client SAP: FID2 meters hold parallel associations (§2.2.2), and a Gurux server
        // holds one. The Public client's association stays open after a counter read, for example.
        var management = new SimulatedMeterServer(identity, state, security, time, firmwareVersion, objectListDiffers);
        var servers = new Dictionary<int, SimulatedMeterServer>
        {
            [SimulatedMeterServer.ManagementClient] = management,
            [SimulatedMeterServer.PublicClient] = new SimulatedMeterServer(identity, state, security, time, firmwareVersion, objectListDiffers),
        };
        using var client = new TcpClient();
        await client.ConnectAsync(host, port, cancellationToken);
        NetworkStream stream = client.GetStream();
        LogConnected(logger, identity.LogicalDeviceName, host, port);

        if (!state.InstallationPushSent)
        {
            await WriteAllAsync(stream, management.InstallationPushMessages(), cancellationToken);
            state.InstallationPushSent = true;
        }

        await WriteAllAsync(stream, management.ConnectivityPushMessages(), cancellationToken);

        try
        {
            while (await ReadFrameAsync(stream, cancellationToken) is { } frame)
            {
                int clientSap = (frame[2] << 8) | frame[3];
                if (servers.TryGetValue(clientSap, out SimulatedMeterServer? server) && server.Handle(frame) is { Length: > 0 } reply)
                {
                    await stream.WriteAsync(reply, cancellationToken);
                }
            }
        }
        catch (IOException ex)
        {
            LogConnectionLost(logger, identity.LogicalDeviceName, ex.Message);
        }
    }

    private static async Task WriteAllAsync(NetworkStream stream, byte[][] messages, CancellationToken cancellationToken)
    {
        foreach (byte[] message in messages)
        {
            await stream.WriteAsync(message, cancellationToken);
        }
    }

    /// <summary>Reads exactly one wrapper frame; null when the peer closed the connection.</summary>
    private static async Task<byte[]?> ReadFrameAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        byte[] header = new byte[WrapperHeaderLength];
        if (!await ReadExactlyOrEndAsync(stream, header, cancellationToken))
        {
            return null;
        }

        byte[] frame = new byte[WrapperHeaderLength + ((header[6] << 8) | header[7])];
        header.CopyTo(frame, 0);

        return await ReadExactlyOrEndAsync(stream, frame.AsMemory(WrapperHeaderLength), cancellationToken) ? frame : null;
    }

    private static async Task<bool> ReadExactlyOrEndAsync(NetworkStream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        try
        {
            await stream.ReadExactlyAsync(buffer, cancellationToken);
            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Meter {LogicalDeviceName} connected to {Host}:{Port}.")]
    private static partial void LogConnected(ILogger logger, string logicalDeviceName, string host, int port);

    [LoggerMessage(Level = LogLevel.Information, Message = "Meter {LogicalDeviceName} lost its connection: {Reason}")]
    private static partial void LogConnectionLost(ILogger logger, string logicalDeviceName, string reason);
}
