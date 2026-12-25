using System.Buffers.Binary;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// One simulated gateway (DCU) on one TCP connection. A request without the gateway prefix is for the gateway itself, which
/// has its own identity, clock, serial number, firmware and object list. A request with the prefix goes to the meter with
/// that address, and the answer gets the prefix back. The meters are served side by side, each of them one frame at a time.
/// Security is end to end, so the gateway never looks into a meter's APDU. Redialling is the fleet's job.
/// </summary>
internal sealed partial class SimulatedGateway(
    MeterIdentity identity,
    MeterState state,
    IReadOnlyList<(MeterIdentity Identity, MeterState State)> meters,
    MeterSecurity security,
    TimeProvider time,
    ILogger logger,
    SimulatorGatewayOptions options,
    string? firmwareVersion = SimulatedMeterServer.DefaultFirmwareVersion,
    GatewayAssociations? associations = null)
{
    private const byte NetworkId = 0;

    public MeterIdentity Identity => identity;

    /// <summary>A meter's address on the gateway's network: its serial, 4 bytes big-endian.</summary>
    public static byte[] AddressOf(uint serial)
    {
        byte[] address = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(address, serial);
        return address;
    }

    public async Task RunAsync(string host, int port, CancellationToken cancellationToken)
    {
        Dictionary<int, SimulatedMeterServer> own = SimulatedMeterServer.CreatePerClient(identity, state, security, time, firmwareVersion);
        MeterBehind[] behind =
        [
            .. meters.Select((meter, index) => new MeterBehind(
                SimulatedMeterServer.CreatePerClient(meter.Identity, meter.State, security, time, firmwareVersion),
                meter.Identity.LogicalDeviceName,
                AddressOf(meter.Identity.Serial),
                IsSilent: index < options.SilentMeters)),
        ];
        Dictionary<string, MeterBehind> byAddress = behind.ToDictionary(meter => Convert.ToHexString(meter.Address));

        using var client = new TcpClient();

        // Answers of two meters are two small writes; without this the second one waits until the first is acknowledged.
        client.NoDelay = true;
        await client.ConnectAsync(host, port, cancellationToken);
        NetworkStream stream = client.GetStream();
        LogConnected(logger, identity.LogicalDeviceName, meters.Count, host, port);

        using var writeLock = new SemaphoreSlim(1);
        using var closing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var serving = new List<Task>();

        try
        {
            await PushAsync(stream, own[SimulatedMeterServer.ManagementClient], behind, cancellationToken);

            while (await SimulatedMeter.ReadFrameAsync(stream, cancellationToken) is { } frame)
            {
                if (!GatewayFrame.IsForMeter(frame))
                {
                    if (options.PushMetersDuringReads && behind.Length > 0)
                    {
                        await ForwardPushAsync(stream, writeLock, behind[0], cancellationToken);
                    }

                    await WriteAsync(stream, writeLock, Answer(own, frame), cancellationToken);
                    continue;
                }

                if (!GatewayFrame.TryUnwrap(frame, out byte networkId, out byte[] address, out byte[] inner)
                    || networkId != NetworkId
                    || !byAddress.TryGetValue(Convert.ToHexString(address), out MeterBehind? meter))
                {
                    LogDiscarded(logger, identity.LogicalDeviceName);
                    continue;
                }

                if (!meter.IsSilent)
                {
                    // A faulted task stays, so the wait in the finally block still reports it.
                    serving.RemoveAll(task => task.IsCompletedSuccessfully);
#pragma warning disable CA2025 // the finally block awaits every one of these tasks before anything they use is disposed
                    serving.Add(ServeAsync(stream, writeLock, meter, inner, closing.Token));
#pragma warning restore CA2025
                }
            }
        }
        catch (IOException ex)
        {
            LogConnectionLost(logger, identity.LogicalDeviceName, ex.Message);
        }
        finally
        {
            await closing.CancelAsync();
            await Task.WhenAll(serving);
            Array.ForEach(behind, meter => meter.Dispose());
        }
    }

    /// <summary>
    /// Pushes as a meter does. A forwarded meter push is the meter's own frame, unchanged and without a gateway prefix: only
    /// its system title tells whose it is.
    /// </summary>
    private async Task PushAsync(NetworkStream stream, SimulatedMeterServer own, MeterBehind[] behind, CancellationToken cancellationToken)
    {
        if (options.PushMetersFirst && behind.Length > 0)
        {
            await SimulatedMeter.WriteAllAsync(stream, behind[0].Servers[SimulatedMeterServer.ManagementClient].ConnectivityPushMessages(), cancellationToken);
        }

        if (!state.InstallationPushSent)
        {
            await SimulatedMeter.WriteAllAsync(stream, own.InstallationPushMessages(), cancellationToken);
            state.InstallationPushSent = true;
        }

        await SimulatedMeter.WriteAllAsync(stream, own.ConnectivityPushMessages(), cancellationToken);
    }

    /// <summary>Forwards a meter's connectivity push while the gateway serves requests, so it takes the meter's turn as a frame does.</summary>
    private static async Task ForwardPushAsync(NetworkStream stream, SemaphoreSlim writeLock, MeterBehind meter, CancellationToken cancellationToken)
    {
        byte[][] messages;
        await meter.Turn.WaitAsync(cancellationToken);
        try
        {
            messages = meter.Servers[SimulatedMeterServer.ManagementClient].ConnectivityPushMessages();
        }
        finally
        {
            meter.Turn.Release();
        }

        foreach (byte[] message in messages)
        {
            await WriteAsync(stream, writeLock, message, cancellationToken);
        }
    }

    /// <summary>Answers one frame for one meter. Ends quietly when the connection closes, so it never faults.</summary>
    private async Task ServeAsync(NetworkStream stream, SemaphoreSlim writeLock, MeterBehind meter, byte[] frame, CancellationToken closing)
    {
        try
        {
            // Called from the read loop, so the frames of one meter queue here in the order they came.
            await meter.Turn.WaitAsync(closing);
            try
            {
                // Leaves the read loop: the meter's own work must not hold up the frames of the others.
                await Task.Yield();
                associations?.Received(meter.Name, frame);
                await Task.Delay(TimeSpan.FromMilliseconds(options.ResponseDelayMilliseconds), time, closing);

                byte[]? answer = Answer(meter.Servers, frame);
                associations?.Answering(meter.Name, frame);
                await WriteAsync(stream, writeLock, answer is { Length: > 0 } ? GatewayFrame.WrapResponse(answer, NetworkId, meter.Address) : null, closing);
            }
            finally
            {
                meter.Turn.Release();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            // The connection is closing; the read loop reports it.
        }
    }

    /// <summary>The answer of the server that holds the client's association; null when there is none.</summary>
    private byte[]? Answer(Dictionary<int, SimulatedMeterServer> servers, byte[] frame)
    {
        int clientSap = (frame[2] << 8) | frame[3];
        if (!servers.TryGetValue(clientSap, out SimulatedMeterServer? server))
        {
            return null;
        }

        try
        {
            return server.Handle(frame);
        }
#pragma warning disable CA1031 // one unreadable APDU must not end the connection that every other meter shares
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogUnreadable(logger, identity.LogicalDeviceName, ex);
            return null;
        }
    }

    private static async Task WriteAsync(NetworkStream stream, SemaphoreSlim writeLock, byte[]? frame, CancellationToken cancellationToken)
    {
        if (frame is not { Length: > 0 })
        {
            return;
        }

        await writeLock.WaitAsync(cancellationToken);
        try
        {
            await stream.WriteAsync(frame, cancellationToken);
        }
        finally
        {
            writeLock.Release();
        }
    }

    /// <summary>A meter behind the gateway for one connection. Its servers share the meter's state, so <see cref="Turn"/> guards them together.</summary>
    private sealed record MeterBehind(Dictionary<int, SimulatedMeterServer> Servers, string Name, byte[] Address, bool IsSilent) : IDisposable
    {
        public SemaphoreSlim Turn { get; } = new(1);

        public void Dispose() => Turn.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Gateway {LogicalDeviceName} with {Count} meters connected to {Host}:{Port}.")]
    private static partial void LogConnected(ILogger logger, string logicalDeviceName, int count, string host, int port);

    [LoggerMessage(Level = LogLevel.Information, Message = "Gateway {LogicalDeviceName} lost its connection: {Reason}")]
    private static partial void LogConnectionLost(ILogger logger, string logicalDeviceName, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Gateway {LogicalDeviceName} discarded a frame: its prefix is malformed or names no meter of this gateway.")]
    private static partial void LogDiscarded(ILogger logger, string logicalDeviceName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gateway {LogicalDeviceName} dropped an APDU that could not be read.")]
    private static partial void LogUnreadable(ILogger logger, string logicalDeviceName, Exception exception);
}
