using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Protocols.Wrapper;
using Sergin.Dlms.Server.Connections;
using Sergin.Dlms.Server.Interfaces;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// Identifies a meter that dialled in by its connectivity push (FID2 §16.4.3): a Data-Notification carrying the
/// logical device name and the IP address. The push's system title, in clear in its 0xDB header, names the Ready meter
/// profile whose keys verify it; its invocation counter must be above the profile's highest, and is stored before the
/// meter is identified. An installation push (§5.1, the logical device name alone) may come first on a meter's first run;
/// it is checked the same way, logged and skipped, so the meter's next frame is a reply, not a push.
/// A gateway (DCU) is identified in the same way, but it may forward pushes of its meters. A push of a device registered under a
/// gateway never identifies the connection: it is skipped unverified, whether its profile is Ready or Pending, and its counter
/// is not stored. The next push must still arrive within the same deadline.
/// </summary>
internal sealed partial class ConnectivityPushIdentifierProvider(
    IDeviceDirectory directory,
    IdentifiedDevices identified,
    IOptions<ConnectorListenerOptions> options,
    ILogger<ConnectivityPushIdentifierProvider> logger) : IDeviceIdentifierProvider
{
    private const int LogicalDeviceNameLength = 16;

    public async Task<Result<string>> GetDeviceIdentifier(ClientConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        // Until the push names the meter there are no settings to read a timeout from: the listener's own applies.
        double timeoutSeconds = options.Value.IdentificationTimeoutSeconds;
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(timeoutSeconds);
        using var expiry = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            while (true)
            {
                TimeSpan remaining = deadline - DateTimeOffset.UtcNow;
                if (remaining <= TimeSpan.Zero)
                {
                    throw new TimeoutException();
                }

                foreach (byte[] frame in WrapperFrame.Split(await connection.WaitForFrameAsync(remaining)))
                {
                    byte[] systemTitle = PushAuthenticator.ReadSystemTitle(frame);
                    DeviceEndpoint? endpoint = await directory.FindReadyAsync(systemTitle, expiry.Token);
                    string title = Convert.ToHexString(systemTitle);

                    // Asked again only for a push that names no Ready profile: a Pending meter's must not refuse its gateway.
                    if (endpoint is { Route: not null } || endpoint is null && await directory.IsBehindGatewayAsync(systemTitle, expiry.Token))
                    {
                        LogBehindGateway(logger, title);
                        continue;
                    }

                    if (endpoint is null)
                    {
                        LogUnknownTitle(logger, title);
                        return Result.Error<string>($"No Ready device profile has system title {title}: refused.");
                    }

                    Push push = ReadPush(frame, endpoint);
                    if (!await directory.TryAcceptPushCounterAsync(endpoint.ProfileId, push.InvocationCounter, expiry.Token))
                    {
                        return Result.Error<string>($"A push for '{push.LogicalDeviceName}' repeats invocation counter {push.InvocationCounter}: refused as a replay.");
                    }

                    if (push.IsConnectivity)
                    {
                        identified.Remember(endpoint);
                        return Result.Success(push.LogicalDeviceName);
                    }

                    LogInstallationPush(logger, push.LogicalDeviceName);
                }
            }
        }
        catch (Exception ex) when (ex is TimeoutException || ex is OperationCanceledException && expiry.IsCancellationRequested)
        {
            return Result.Error<string>($"No connectivity push arrived within {timeoutSeconds} s.");
        }
#pragma warning disable CA1031 // anything a connection sends that is not a readable push, or a lookup that fails, is a reason to refuse it
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return Result.Error<string>($"The first frame is not a readable connectivity push: {ex.Message}");
        }
    }

    /// <summary>The push body is the logical device name, then (connectivity only) the IP address.</summary>
    private static Push ReadPush(byte[] frame, DeviceEndpoint endpoint)
    {
        // Opened and verified here: the Gurux-based deciphering in Sergin.Dlms does not check the tag.
        AuthenticPush authentic = PushAuthenticator.Open(frame, endpoint.EncryptionKey, endpoint.AuthenticationKey);
        byte[] plain = WrapperFrame.Build((ushort)((frame[2] << 8) | frame[3]), (ushort)((frame[4] << 8) | frame[5]), authentic.Apdu);

        var pdu = XElement.Parse(new WrapperMessage(plain).XmlPdu);
        if (pdu.Name.LocalName != "DataNotification")
        {
            throw new InvalidDataException($"Expected a Data-Notification, received {pdu.Name.LocalName}.");
        }

        XElement body = pdu.Descendants("DataValue").Single().Elements().First();
        int elements = body.Name.LocalName == "Structure" ? body.Elements().Count() : 1;
        string hex = body.DescendantsAndSelf("OctetString").First().Attribute("Value")?.Value
            ?? throw new InvalidDataException("The push carries no logical device name.");
        string name = Encoding.ASCII.GetString(Convert.FromHexString(hex));

        if (name.Length != LogicalDeviceNameLength)
        {
            throw new InvalidDataException($"'{name}' is not a {LogicalDeviceNameLength}-character logical device name.");
        }

        if (!PushAuthenticator.TitleMatchesName(authentic.SystemTitle, name) || name != endpoint.LogicalDeviceName)
        {
            throw new InvalidDataException($"The push names '{name}' but was sent under system title {Convert.ToHexString(authentic.SystemTitle)}.");
        }

        return new Push(name, authentic.InvocationCounter, IsConnectivity: elements >= 2);
    }

    private sealed record Push(string LogicalDeviceName, uint InvocationCounter, bool IsConnectivity);

    [LoggerMessage(Level = LogLevel.Information, Message = "Meter {LogicalDeviceName} sent its installation push.")]
    private static partial void LogInstallationPush(ILogger logger, string logicalDeviceName);

    [LoggerMessage(EventName = "connector.identification.behind-gateway", Level = LogLevel.Information,
        Message = "connector.identification.behind-gateway: the device with system title {SystemTitle} is registered under a gateway, so its push does not identify this connection; it is skipped.")]
    private static partial void LogBehindGateway(ILogger logger, string systemTitle);

    [LoggerMessage(EventName = "connector.identification.unknown-title", Level = LogLevel.Warning,
        Message = "connector.identification.unknown-title: no Ready device profile has system title {SystemTitle}; the connection is refused.")]
    private static partial void LogUnknownTitle(ILogger logger, string systemTitle);
}
