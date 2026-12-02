using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using Sergin.Dlms;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Protocols.Wrapper;
using Sergin.Dlms.Server.Connections;
using Sergin.Dlms.Server.Interfaces;

namespace Sergin.MeterMinder.Hosts.Connector.Identification;

/// <summary>
/// Identifies a meter that dialled in by its connectivity push (FID2 §16.4.3): a Data-Notification carrying the
/// logical device name and the IP address. An installation push (§5.1, the logical device name alone) may come
/// first on a meter's first run; it is logged and skipped, so the meter's next frame is a reply, not a push.
/// </summary>
internal sealed partial class ConnectivityPushIdentifierProvider(
    IOptions<ConnectorOptions> options,
    ILogger<ConnectivityPushIdentifierProvider> logger) : IDeviceIdentifierProvider
{
    private const int LogicalDeviceNameLength = 16;

    public async Task<Result<string>> GetDeviceIdentifier(ClientConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        ConnectorOptions settings = options.Value;
        DateTimeOffset deadline = DateTimeOffset.UtcNow.AddSeconds(settings.IdentificationTimeoutSeconds);
        GcmCipheringSettings ciphering = Ciphering(settings);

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
                    Push push = ReadPush(frame, ciphering);
                    if (push.IsConnectivity)
                    {
                        return Result.Success(push.LogicalDeviceName);
                    }

                    LogInstallationPush(logger, push.LogicalDeviceName);
                }
            }
        }
        catch (TimeoutException)
        {
            return Result.Error<string>($"No connectivity push arrived within {settings.IdentificationTimeoutSeconds} s.");
        }
#pragma warning disable CA1031 // anything a connection sends that is not a readable push is a reason to refuse it
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return Result.Error<string>($"The first frame is not a readable connectivity push: {ex.Message}");
        }
    }

    private static GcmCipheringSettings Ciphering(ConnectorOptions settings) => new()
    {
        Security = Security.AuthenticationEncryption,
        SecuritySuite = SecuritySuite.Suite0,
        EncryptionKey = Convert.FromHexString(settings.EncryptionKey),
        AuthenticationKey = Convert.FromHexString(settings.AuthenticationKey),
        HesSystemTitle = Encoding.ASCII.GetBytes(settings.ClientSystemTitle),
    };

    /// <summary>The push body is the logical device name, then (connectivity only) the IP address.</summary>
    private static Push ReadPush(byte[] frame, GcmCipheringSettings ciphering)
    {
        var pdu = XElement.Parse(new WrapperMessage(frame, ciphering).XmlPdu);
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

        return new Push(name, IsConnectivity: elements >= 2);
    }

    private sealed record Push(string LogicalDeviceName, bool IsConnectivity);

    [LoggerMessage(Level = LogLevel.Information, Message = "Meter {LogicalDeviceName} sent its installation push.")]
    private static partial void LogInstallationPush(ILogger logger, string logicalDeviceName);
}
