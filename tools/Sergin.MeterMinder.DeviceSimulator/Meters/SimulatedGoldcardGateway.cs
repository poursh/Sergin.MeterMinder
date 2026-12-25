using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// One simulated Goldcard gateway (DCU) on one TCP connection. It logs in with its number, and once that is answered it sends
/// heartbeats and takes requests. One sign-in, without the gateway prefix and with a password, opens the DCU and every meter
/// behind it; a request with the prefix goes to the meter with that number. Requests are answered one at a time, in the order
/// they came. Redialling is the fleet's job.
/// </summary>
internal sealed partial class SimulatedGoldcardGateway(
    string number,
    MeterState state,
    IReadOnlyList<(string Number, MeterState State)> meters,
    SimulatorGoldcardOptions options,
    GoldcardRecord record,
    TimeProvider time,
    ILogger logger,
    string? firmwareVersion = SimulatedMeterServer.DefaultFirmwareVersion)
{
    private const int WrapperHeaderLength = 8;
    private const byte NetworkId = 0;
    private const byte Signal = 9;
    private const byte AssociationRequest = 0x60;
    private const byte ReleaseRequest = 0x62;

    // What counts as a confirmation of a push: the DLMS confirmation, or the notification's own code sent back.
    private const byte DataNotification = 0x0F;
    private const byte DataNotificationConfirm = 0x10;

    // association-result [2]: an INTEGER of 0, accepted.
    private static readonly byte[] acceptedResult = [0xA2, 0x03, 0x02, 0x01, 0x00];

    // Exception response: service not allowed, operation not possible.
    private static readonly byte[] notSignedIn = [0xD8, 0x01, 0x01];

    // The push goes on across connections: the next block comes only after a confirmation.
    private readonly Lock pushGate = new();
    private uint pushBlock = 1;
    private bool pushIsUnconfirmed;

    /// <summary>The DCU number, which is also its logical device name.</summary>
    public string Number => number;

    public async Task RunAsync(string host, int port, CancellationToken cancellationToken)
    {
        using var client = new TcpClient();

        // A heartbeat or push and the answer after it are small writes; without this the second waits for an acknowledgement.
        client.NoDelay = true;
        await client.ConnectAsync(host, port, cancellationToken);
        LogConnected(logger, number, meters.Count, host, port);

        using var line = new Line(client.GetStream());
        using var closing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var requests = Channel.CreateUnbounded<byte[]>();
        Task working = Task.CompletedTask;
        bool loggedIn = false;

        try
        {
            await line.WriteAsync(GoldcardMessages.Login(number, Signal, options.ShortLengths), cancellationToken);

            while (await SimulatedMeter.ReadFrameAsync(line.Stream, cancellationToken) is { } frame)
            {
                if (loggedIn)
                {
                    Receive(frame, line, requests.Writer);
                }
                else if (GoldcardMessages.IsLoginAnswer(frame, number))
                {
                    loggedIn = true;
                    record.LoggedIn();
#pragma warning disable CA2025 // the finally block awaits both tasks before anything they use is disposed
                    working = Task.WhenAll(SendHeartbeatsAsync(line, closing.Token), ServeAsync(line, requests.Reader, closing.Token));
#pragma warning restore CA2025
                }
            }
        }
        catch (IOException ex)
        {
            LogConnectionLost(logger, number, ex.Message);
        }
        finally
        {
            await closing.CancelAsync();
            await working;
        }
    }

    private void Receive(byte[] frame, Line line, ChannelWriter<byte[]> requests)
    {
        if (frame.Length <= WrapperHeaderLength)
        {
            return;
        }

        if (GoldcardMessages.IsHeartbeatAnswer(frame, number))
        {
            record.HeartbeatAnswered();
        }
        else if (frame[WrapperHeaderLength] is DataNotification or DataNotificationConfirm)
        {
            ConfirmPush();
        }
        else if (!GoldcardMessages.IsLoginAnswer(frame, number))
        {
            record.Waiting(line.RequestReceived());
            requests.TryWrite(frame);
        }
    }

    private async Task SendHeartbeatsAsync(Line line, CancellationToken closing)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(options.HeartbeatSeconds), time, closing);
                await SendHeartbeatAsync(line, closing);
                if (HasUnconfirmedPush())
                {
                    await SendPushAsync(line, closing);
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            // The connection is closing; the read loop reports it.
        }
    }

    private Task SendHeartbeatAsync(Line line, CancellationToken cancellationToken)
        => line.WriteAsync(GoldcardMessages.Heartbeat(number, Signal, options.ShortLengths), cancellationToken);

    private async Task SendPushAsync(Line line, CancellationToken cancellationToken)
    {
        if (meters.Count == 0)
        {
            return;
        }

        uint block;
        lock (pushGate)
        {
            pushIsUnconfirmed = true;
            block = pushBlock;
        }

        record.PushSent();
        await line.WriteAsync(GoldcardMessages.Push(block, meters[0].Number), cancellationToken);
    }

    private bool HasUnconfirmedPush()
    {
        lock (pushGate)
        {
            return pushIsUnconfirmed;
        }
    }

    private void ConfirmPush()
    {
        lock (pushGate)
        {
            if (pushIsUnconfirmed)
            {
                pushIsUnconfirmed = false;
                pushBlock++;
            }
        }

        record.Confirmed();
    }

    /// <summary>Answers the requests of one connection, one after the other. Ends quietly when the connection closes.</summary>
    private async Task ServeAsync(Line line, ChannelReader<byte[]> requests, CancellationToken closing)
    {
        var devices = new Devices(
            new SimulatedMeterServer(number, isGateway: true, state, options.Password, time, firmwareVersion),
            [
                .. meters.Select((meter, index) => new MeterBehind(
                    new SimulatedMeterServer(meter.Number, isGateway: false, meter.State, options.Password, time, firmwareVersion),
                    Encoding.ASCII.GetBytes(meter.Number),
                    IsSilent: index < options.SilentMeters)),
            ]);

        try
        {
            await foreach (byte[] frame in requests.ReadAllAsync(closing))
            {
                byte[]? answer = Answer(devices, frame);
                if (answer is not { Length: > 0 })
                {
                    line.RequestDone();
                    continue;
                }

                if (frame[WrapperHeaderLength] is not (AssociationRequest or ReleaseRequest))
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(options.ResponseDelayMilliseconds), time, closing);
                }

                if (options.HeartbeatDuringReads)
                {
                    await SendHeartbeatAsync(line, closing);
                }

                if (options.PushDuringReads)
                {
                    await SendPushAsync(line, closing);
                }

                // Before the write: the next request may follow the answer at once.
                line.RequestDone();
                await line.WriteAsync(answer, closing);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            // The connection is closing; the read loop reports it.
        }
    }

    /// <summary>The whole answer frame, or null when the DCU does not answer.</summary>
    private byte[]? Answer(Devices devices, byte[] frame)
        => GatewayFrame.IsForMeter(frame) ? AnswerForMeter(devices, frame) : AnswerForDcu(devices, frame);

    private byte[]? AnswerForDcu(Devices devices, byte[] frame)
    {
        byte service = frame[WrapperHeaderLength];
        if (service is not (AssociationRequest or ReleaseRequest))
        {
            return AnswerSignedIn(devices, devices.Own, frame);
        }

        byte[]? answer = Handle(devices.Own, frame);

        // The meters sign in and out with the DCU, so that they are ready without a sign-in of their own.
        foreach (MeterBehind meter in devices.Behind)
        {
            Handle(meter.Server, frame);
        }

        if (service == ReleaseRequest)
        {
            devices.IsSignedIn = false;
            return answer;
        }

        devices.IsSignedIn = answer.AsSpan().IndexOf(acceptedResult) >= 0;
        if (devices.IsSignedIn)
        {
            record.SignedIn();
        }
        else
        {
            record.SignInRefused();
            LogSignInRefused(logger, number);
        }

        return answer;
    }

    private byte[]? AnswerForMeter(Devices devices, byte[] frame)
    {
        if (!GatewayFrame.TryUnwrap(frame, out byte networkId, out byte[] address, out byte[] inner)
            || networkId != NetworkId
            || devices.Behind.FirstOrDefault(meter => meter.Address.AsSpan().SequenceEqual(address)) is not { } meter
            || inner[WrapperHeaderLength] is AssociationRequest or ReleaseRequest)
        {
            record.RequestRefused();
            LogDiscarded(logger, number);
            return null;
        }

        if (meter.IsSilent)
        {
            return null;
        }

        return AnswerSignedIn(devices, meter.Server, inner) is { Length: > 0 } answer
            ? GatewayFrame.WrapResponse(answer, NetworkId, meter.Address)
            : null;
    }

    private byte[]? AnswerSignedIn(Devices devices, SimulatedMeterServer server, byte[] frame)
    {
        if (devices.IsSignedIn)
        {
            return Handle(server, frame);
        }

        record.RequestRefused();

        // Back from the server address to the client's.
        return [0, 1, frame[4], frame[5], frame[2], frame[3], 0, (byte)notSignedIn.Length, .. notSignedIn];
    }

    private byte[]? Handle(SimulatedMeterServer server, byte[] frame)
    {
        try
        {
            return server.Handle(frame);
        }
#pragma warning disable CA1031 // one unreadable APDU must not end the connection
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Only the type: a sign-in carries the password, and the message may quote what it could not read.
            LogUnreadable(logger, number, ex.GetType().Name);
            return null;
        }
    }

    /// <summary>The DCU and its meters for one connection, and the sign-in they share.</summary>
    private sealed class Devices(SimulatedMeterServer own, MeterBehind[] behind)
    {
        public SimulatedMeterServer Own => own;
        public MeterBehind[] Behind => behind;
        public bool IsSignedIn { get; set; }
    }

    /// <summary>A meter behind the DCU; its address is its number in ASCII.</summary>
    private sealed record MeterBehind(SimulatedMeterServer Server, byte[] Address, bool IsSilent);

    /// <summary>One connection: whole frames only, and how many requests still wait for their answer.</summary>
    private sealed class Line(NetworkStream stream) : IDisposable
    {
        private readonly SemaphoreSlim writeLock = new(1);
        private int waiting;

        public NetworkStream Stream => stream;

        public int RequestReceived() => Interlocked.Increment(ref waiting);

        public void RequestDone() => Interlocked.Decrement(ref waiting);

        public async Task WriteAsync(byte[] frame, CancellationToken cancellationToken)
        {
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

        public void Dispose() => writeLock.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Goldcard gateway {Number} with {Count} meters connected to {Host}:{Port}.")]
    private static partial void LogConnected(ILogger logger, string number, int count, string host, int port);

    [LoggerMessage(Level = LogLevel.Information, Message = "Goldcard gateway {Number} lost its connection: {Reason}")]
    private static partial void LogConnectionLost(ILogger logger, string number, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Goldcard gateway {Number} refused a sign-in.")]
    private static partial void LogSignInRefused(ILogger logger, string number);

    [LoggerMessage(Level = LogLevel.Information, Message = "Goldcard gateway {Number} discarded a frame: its prefix is malformed, names no meter of this gateway, or stands before a sign-in or release.")]
    private static partial void LogDiscarded(ILogger logger, string number);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Goldcard gateway {Number} dropped an APDU that could not be read ({Error}).")]
    private static partial void LogUnreadable(ILogger logger, string number, string error);
}
