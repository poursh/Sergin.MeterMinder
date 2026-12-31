using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using Sergin.Dlms;
using Sergin.Dlms.Connections;
using Sergin.Dlms.Protocols.Wrapper;
using Sergin.Dlms.Server.Connections;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>
/// The smallest possible HES for driving one simulated meter: accepts one connection and talks to it with
/// the real Sergin.Dlms client, the same code the Connector uses.
/// </summary>
internal sealed class RawHes : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private ClientConnection? connection;
    private DeviceConnection? deviceConnection;

    public RawHes() => listener.Start();

    public DeviceConnection Connection => deviceConnection!;

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    public async Task AcceptAsync()
    {
        TcpClient client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
        connection = new ClientConnection(client);
        deviceConnection = new DeviceConnection("meter", connection);
    }

    /// <summary>Reads unsolicited frames (pushes), splitting any that arrived together in one read.</summary>
    public async Task<IReadOnlyList<byte[]>> ReadFramesAsync(int count, TimeSpan timeout)
    {
        var frames = new List<byte[]>();
        while (frames.Count < count)
        {
            frames.AddRange(WrapperFrame.Split(await connection!.WaitForFrameAsync(timeout)));
        }

        return frames;
    }

    public DeviceContext CreateContext(string authenticationKeyHex = TestKeys.AuthenticationKeyHex, bool readCounterFirst = true)
    {
        var configuration = new DeviceConfiguration(TestKeys.HesSystemTitle)
        {
            DeviceId = "meter",
            WrapperSettings = new WrapperSettings { SourceAddress = 1, DestinationAddress = 1 },
            HightLevelSecuritySettings = new HightLevelSecuritySettings
            {
                AuthenticationKey = authenticationKeyHex,
                EncryptionKey = TestKeys.EncryptionKeyHex,
                InvocationCounterObjectId = readCounterFirst ? "0-0:43.1.0*255" : null!,
            },
        };

        return new DeviceContext(configuration, deviceConnection!);
    }

    /// <summary>Deciphers a push and returns the first octet string in its body, read as ASCII.</summary>
    public static string FirstOctetStringOfPush(byte[] frame, byte[] meterSystemTitle)
    {
        var message = new WrapperMessage(frame, new GcmCipheringSettings
        {
            Security = Security.AuthenticationEncryption,
            SecuritySuite = SecuritySuite.Suite0,
            EncryptionKey = TestKeys.EncryptionKey,
            AuthenticationKey = TestKeys.AuthenticationKey,
            HesSystemTitle = Encoding.ASCII.GetBytes(TestKeys.HesSystemTitle),
            DeviceSystemTitle = meterSystemTitle,
        });

        XElement octetString = XElement.Parse(message.XmlPdu).Descendants("OctetString").First();
        return Encoding.ASCII.GetString(Convert.FromHexString(octetString.Attribute("Value")!.Value));
    }

    /// <summary>The first data element of a Get response: its type name and its hex value.</summary>
    public static (string Type, string Hex) DataOf(string getResponseXml)
    {
        XElement data = XElement.Parse(getResponseXml).Descendants("Data").First().Elements().First();
        return (data.Name.LocalName, data.Attribute("Value")?.Value ?? string.Empty);
    }

    public void Dispose()
    {
        deviceConnection?.Dispose();
        connection?.Dispose();
        listener.Dispose();
    }
}
