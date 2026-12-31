using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>
/// Stands between a simulated gateway and the Connector, and gives every ciphered Get answer of one meter behind the gateway the
/// invoke id 1, which no request to it carries. Everything else passes unchanged.
/// </summary>
internal sealed class StaleAnswerProxy : IAsyncDisposable
{
    private const int HeaderLength = 8;
    private const int CounterLength = 4;
    private const int TagLength = 12;
    private const byte GatewayResponse = 0xE7;
    private const byte CipheredGetResponse = 0xCC;

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly byte[] meterTitle;
    private readonly Task running;
    private int changed;

    public StaleAnswerProxy(int connectorPort, byte[] meterTitle)
    {
        this.meterTitle = meterTitle;
        listener.Start();
        running = RunAsync(connectorPort);
    }

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>How many answers got the other invoke id.</summary>
    public int Changed => Volatile.Read(ref changed);

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        await running;
        listener.Dispose();
        stop.Dispose();
    }

    private async Task RunAsync(int connectorPort)
    {
        try
        {
            using TcpClient gateway = await listener.AcceptTcpClientAsync(stop.Token);
            using var connector = new TcpClient();
            await connector.ConnectAsync(IPAddress.Loopback, connectorPort, stop.Token);
            Task requests = connector.GetStream().CopyToAsync(gateway.GetStream(), stop.Token);
            await Task.WhenAll(requests, AnswerAsync(gateway.GetStream(), connector.GetStream()));
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException)
        {
            // The test ended.
        }
    }

    private async Task AnswerAsync(NetworkStream from, NetworkStream to)
    {
        byte[] header = new byte[HeaderLength];
        while (await from.ReadAtLeastAsync(header, HeaderLength, throwOnEndOfStream: false, stop.Token) == HeaderLength)
        {
            byte[] body = new byte[(header[6] << 8) | header[7]];
            await from.ReadExactlyAsync(body, stop.Token);
            Change(body);
            await to.WriteAsync((byte[])[.. header, .. body], stop.Token);
        }
    }

    private void Change(byte[] body)
    {
        if (body[0] != GatewayResponse)
        {
            return;
        }

        Span<byte> apdu = body.AsSpan(3 + body[2]);
        if (apdu[0] != CipheredGetResponse)
        {
            return;
        }

        // Tag, length, security control, counter, text, authentication tag.
        int control = 1 + (apdu[1] < 0x80 ? 1 : 1 + (apdu[1] & 0x7F));
        int text = control + 1 + CounterLength;
        byte[] nonce = [.. meterTitle, .. apdu.Slice(control + 1, CounterLength)];
        byte[] associated = [apdu[control], .. TestKeys.AuthenticationKey];
        byte[] plain = new byte[apdu.Length - text - TagLength];
        using var cipher = new AesGcm(TestKeys.EncryptionKey, TagLength);
        cipher.Decrypt(nonce, apdu.Slice(text, plain.Length), apdu[^TagLength..], plain, associated);

        // Get-response, its kind, invoke id and priority.
        plain[2] = 0xC1;
        cipher.Encrypt(nonce, plain, apdu.Slice(text, plain.Length), apdu[^TagLength..], associated);
        Interlocked.Increment(ref changed);
    }
}
