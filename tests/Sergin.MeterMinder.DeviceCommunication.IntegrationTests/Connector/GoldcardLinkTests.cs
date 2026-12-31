using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Sergin.Dlms.Server.Connections;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

/// <summary>When a Goldcard DCU's connection is answered, and when not, driven frame by frame over a loopback socket.</summary>
public sealed class GoldcardLinkTests : IDisposable
{
    private const string Number = "GCED90000005";
    private const string LoginAnswer = "0001000100010012AA030C474345443930303030303035000000";
    private const string HeartbeatAnswer = "0001000100010011CC030C4743454439303030303030350000";

    // A heartbeat whose number is longer than the frame, and a login with an empty one.
    private const string CutHeartbeat = "00010001000100060C010C474345";
    private const string EmptyLogin = "00010001000100060A0100001109";

    private static readonly byte[] login = Convert.FromHexString("00010001000100120A010C4743454439303030303030350011098ECF");
    private static readonly byte[] heartbeat = Convert.FromHexString("00010001000100120C010C4743454439303030303030351109DE05");

    // No answer looks like it, so it shows where the answers before it end.
    private static readonly byte[] marker = Convert.FromHexString("0001000100010002FFFF");

    private readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(20));
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly TcpClient dcu = new() { NoDelay = true };
    private readonly Warnings warnings = new();
    private readonly ClientConnection connection;
    private readonly GoldcardLink link;

    public GoldcardLinkTests()
    {
        listener.Start();
        dcu.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        connection = new ClientConnection(listener.AcceptTcpClient());
        link = new GoldcardLink(connection, Number, warnings);
    }

    public void Dispose()
    {
        connection.Dispose();
        dcu.Dispose();
        listener.Dispose();
        stop.Dispose();
    }

    [Fact]
    public async Task Heartbeat_before_the_login_answer_is_answered_after_it()
    {
        link.Handle(heartbeat);

        await link.AnswerLoginAsync(stop.Token);

        Assert.Equal([LoginAnswer, HeartbeatAnswer], [await ReadFrameAsync(), await ReadFrameAsync()]);
    }

    // The answer on its way is the answer to both.
    [Fact]
    public async Task Login_repeated_before_its_answer_is_answered_once()
    {
        link.Handle(login);

        await link.AnswerLoginAsync(stop.Token);
        await connection.SendAsync(marker, stop.Token);

        Assert.Equal([LoginAnswer, Convert.ToHexString(marker)], [await ReadFrameAsync(), await ReadFrameAsync()]);
    }

    // The DCU reads nothing for a while, so a large write keeps the socket busy and the answers have to wait behind it.
    [Fact]
    public async Task Only_one_answer_waits_to_be_sent()
    {
        await link.AnswerLoginAsync(stop.Token);
        Assert.Equal(LoginAnswer, await ReadFrameAsync());
        byte[] large = new byte[4 * 1024 * 1024];
        int written = 0;
        Task blocking;
        do
        {
            // The system takes some of it at once, how much depends on its buffers.
            blocking = connection.SendAsync(large, stop.Token);
            written++;
            await Task.WhenAny(blocking, Task.Delay(200, stop.Token));
        }
        while (blocking.IsCompleted);

        link.Handle(heartbeat);
        link.Handle(heartbeat);
        link.Handle(login);
        Task marking = connection.SendAsync(marker, stop.Token);

        for (int i = 0; i < written; i++)
        {
            await dcu.GetStream().ReadExactlyAsync(large, stop.Token);
        }

        Assert.Equal([HeartbeatAnswer, Convert.ToHexString(marker)], [await ReadFrameAsync(), await ReadFrameAsync()]);
        await Task.WhenAll(blocking, marking);

        // The next one is answered again, once the one before has been sent.
        while (dcu.Available == 0)
        {
            link.Handle(heartbeat);
            await Task.Delay(10, stop.Token);
        }

        Assert.Equal(HeartbeatAnswer, await ReadFrameAsync());
    }

    [Fact]
    public async Task Unreadable_login_or_heartbeat_is_warned_of_once_and_keeps_the_connection()
    {
        await link.AnswerLoginAsync(stop.Token);
        Assert.Equal(LoginAnswer, await ReadFrameAsync());

        link.Handle(Convert.FromHexString(CutHeartbeat));
        link.Handle(Convert.FromHexString(EmptyLogin));
        link.Handle(heartbeat);

        Assert.Equal(HeartbeatAnswer, await ReadFrameAsync());
        Assert.True(connection.IsConnected);
        string warning = Assert.Single(warnings.Lines);
        Assert.Contains(Number, warning, StringComparison.Ordinal);
        Assert.DoesNotContain("0C010C", warning, StringComparison.OrdinalIgnoreCase);
    }

    // An answer to a request that no longer waits is nothing to answer or to warn of: to a sign-in, a release, a Get, a Set, an
    // Action, and the two errors.
    [Theory]
    [InlineData("6103A10101")]
    [InlineData("6303800100")]
    [InlineData("C4014F00090C07E70311050A2A06008000FF")]
    [InlineData("C5014F00")]
    [InlineData("C7014F0000")]
    [InlineData("D80101")]
    [InlineData("0E010600")]
    public async Task Late_answer_is_dropped_without_an_answer_or_a_warning(string apdu)
    {
        await link.AnswerLoginAsync(stop.Token);
        Assert.Equal(LoginAnswer, await ReadFrameAsync());

        link.Handle(Convert.FromHexString($"000100010001{apdu.Length / 2:X4}{apdu}"));
        await connection.SendAsync(marker, stop.Token);

        Assert.Equal(Convert.ToHexString(marker), await ReadFrameAsync());
        Assert.Empty(warnings.Lines);
        Assert.True(connection.IsConnected);
    }

    private async Task<string> ReadFrameAsync()
    {
        byte[] header = new byte[8];
        await dcu.GetStream().ReadExactlyAsync(header, stop.Token);
        byte[] apdu = new byte[(header[6] << 8) | header[7]];
        await dcu.GetStream().ReadExactlyAsync(apdu, stop.Token);
        return Convert.ToHexString([.. header, .. apdu]);
    }

    private sealed class Warnings : ILogger
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Lines.Add($"{formatter(state, exception)} {exception}");
            }
        }
    }
}
