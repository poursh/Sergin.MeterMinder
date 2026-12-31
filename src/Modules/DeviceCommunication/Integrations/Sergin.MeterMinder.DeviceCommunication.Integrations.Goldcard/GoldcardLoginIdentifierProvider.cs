using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Server.Connections;
using Sergin.Dlms.Server.Interfaces;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

/// <summary>
/// Identifies a Goldcard DCU by its login: its first frame, whose number must be the logical device name of a Ready profile that
/// signs in with a password. The number is all there is, so the login proves nothing. An unknown number, or any other first
/// frame, is refused without an answer. A known DCU's connection gets its <see cref="GoldcardLink"/> before the login is answered.
/// </summary>
internal sealed partial class GoldcardLoginIdentifierProvider(
    IDeviceDirectory directory,
    IdentifiedDevices identified,
    IOptions<ConnectorListenerOptions> options,
    ILogger<GoldcardLoginIdentifierProvider> logger) : IDeviceIdentifierProvider
{
    // A frame in the queue is taken at once; this is only how long an empty queue is waited for.
    private static readonly TimeSpan queued = TimeSpan.FromMilliseconds(50);

    public async Task<Result<string>> GetDeviceIdentifier(ClientConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var timeout = TimeSpan.FromSeconds(options.Value.IdentificationTimeoutSeconds);
        using var expiry = new CancellationTokenSource(timeout);

        try
        {
            byte[] frame = await connection.WaitForFrameAsync(timeout, expiry.Token);
            if (!GoldcardFrames.TryRead(frame, out GoldcardFrameKind kind, out string number, out byte? signal) || kind != GoldcardFrameKind.Login)
            {
                return Result.Error<string>("The first frame is not a readable Goldcard login: refused.");
            }

            if (await directory.FindReadyByNameAsync(number, expiry.Token) is not { } endpoint)
            {
                LogUnknownDcu(logger, number);
                return Result.Error<string>($"No Ready Goldcard DCU is named '{number}': refused.");
            }

            var link = new GoldcardLink(connection, number, logger);
            connection.DataReceived += link.OnDataReceived;
            identified.Remember(endpoint);
            await link.AnswerLoginAsync(expiry.Token);
            LogLoggedIn(logger, number, signal);
            await HandleQueuedAsync(connection, link, expiry.Token);

            return Result.Success(number);
        }
        catch (Exception ex) when (ex is TimeoutException || ex is OperationCanceledException && expiry.IsCancellationRequested)
        {
            return Result.Error<string>($"No Goldcard login was completed within {timeout.TotalSeconds} s.");
        }
#pragma warning disable CA1031 // a connection that breaks, or a lookup that fails, is a reason to refuse it
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return Result.Error<string>($"The Goldcard login could not be handled: {ex.Message}");
        }
    }

    /// <summary>What came behind the login before the link was attached, a heartbeat in the same packet say: nobody else takes it.</summary>
    private static async Task HandleQueuedAsync(ClientConnection connection, GoldcardLink link, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                link.Handle(await connection.WaitForFrameAsync(queued, cancellationToken));
            }
        }
        catch (TimeoutException)
        {
            // The queue is empty, and the link gets every frame from now on.
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Goldcard DCU {Number} logged in; its signal is {Signal} (0 to 31).")]
    private static partial void LogLoggedIn(ILogger logger, string number, byte? signal);

    [LoggerMessage(EventName = "device-communication.identification.unknown-dcu", Level = LogLevel.Warning,
        Message = "device-communication.identification.unknown-dcu: no Ready Goldcard DCU is named {Number}; the connection is refused.")]
    private static partial void LogUnknownDcu(ILogger logger, string number);
}
