using Microsoft.Extensions.Logging;
using Sergin.Dlms.Server.Connections;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

/// <summary>
/// What becomes of the frames on one Goldcard DCU's connection that answer no request, from its login until it closes. A heartbeat
/// or another login is answered, also while a request waits, but never before the first login is; one with another DCU's number
/// closes the connection. A push is dropped without a confirmation, since nothing here stores it, and its content is never logged.
/// Anything else came too late for its request, and is dropped.
/// </summary>
internal sealed partial class GoldcardLink(ClientConnection connection, string number, ILogger logger)
{
    private readonly Lock gate = new();
    private bool loggedIn;
    private bool heartbeatHeld;
    private bool answering;
    private bool unreadable;
    private int pushes;

    /// <summary>Answers the login, and then a heartbeat that came before this was sent.</summary>
    public async Task AnswerLoginAsync(CancellationToken cancellationToken)
    {
        await connection.SendAsync(GoldcardFrames.LoginAnswer(number), cancellationToken);

        lock (gate)
        {
            loggedIn = true;
            if (!heartbeatHeld)
            {
                return;
            }
        }

        Answer(GoldcardFrameKind.Heartbeat);
    }

    /// <summary>The connection's <see cref="ClientConnection.DataReceived"/> handler. It runs on the read loop, so it never waits.</summary>
    public void OnDataReceived(object? sender, ClientConnectionDataReceivedEventArgs e) => Handle(e.ReceievedData);

    public void Handle(byte[] frame)
    {
        if (!GoldcardFrames.TryRead(frame, out GoldcardFrameKind kind, out string sentNumber, out _))
        {
            // Its bytes are not logged: nobody knows what is in them.
            if (GoldcardFrames.IsUnsolicited(frame) && !Interlocked.Exchange(ref unreadable, true))
            {
                LogUnreadable(logger, number);
            }

            return;
        }

        if (kind == GoldcardFrameKind.Push)
        {
            // The DCU repeats an unconfirmed push, so one line for each connection.
            if (Interlocked.Increment(ref pushes) == 1)
            {
                LogPush(logger, number);
            }

            return;
        }

        if (sentNumber != number)
        {
            LogOtherNumber(logger, number, sentNumber);
            connection.Dispose();
            return;
        }

        lock (gate)
        {
            if (!loggedIn)
            {
                // The login answer on its way also answers a repeated login.
                heartbeatHeld |= kind == GoldcardFrameKind.Heartbeat;
                return;
            }
        }

        Answer(kind);
    }

    /// <summary>One answer at a time: while one waits to be sent, a DCU that keeps asking gets no further ones.</summary>
    private void Answer(GoldcardFrameKind kind)
    {
        if (!Interlocked.Exchange(ref answering, true))
        {
            _ = AnswerAsync(kind == GoldcardFrameKind.Login ? GoldcardFrames.LoginAnswer(number) : GoldcardFrames.HeartbeatAnswer(number));
        }
    }

    private async Task AnswerAsync(byte[] answer)
    {
        try
        {
            await connection.SendAsync(answer);
        }
#pragma warning disable CA1031 // nobody awaits this: a connection that cannot send has ended, and its read loop closes it
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogNotAnswered(logger, number, ex.Message);
        }
        finally
        {
            Volatile.Write(ref answering, false);
        }
    }

    [LoggerMessage(EventName = "device-communication.goldcard.push-dropped", Level = LogLevel.Warning,
        Message = "device-communication.goldcard.push-dropped: Goldcard DCU {Number} pushes readings or events. They are not stored, so they are not confirmed either; later ones on this connection are not logged.")]
    private static partial void LogPush(ILogger logger, string number);

    [LoggerMessage(EventName = "device-communication.goldcard.other-number", Level = LogLevel.Warning,
        Message = "device-communication.goldcard.other-number: the connection of Goldcard DCU {Number} sent the number {SentNumber}; it is closed.")]
    private static partial void LogOtherNumber(ILogger logger, string number, string sentNumber);

    [LoggerMessage(EventName = "device-communication.goldcard.unreadable", Level = LogLevel.Warning,
        Message = "device-communication.goldcard.unreadable: Goldcard DCU {Number} sent a login or heartbeat that cannot be read. It is not answered; later ones on this connection are not logged.")]
    private static partial void LogUnreadable(ILogger logger, string number);

    [LoggerMessage(Level = LogLevel.Information, Message = "Goldcard DCU {Number} was not answered: {Error}")]
    private static partial void LogNotAnswered(ILogger logger, string number, string error);
}
