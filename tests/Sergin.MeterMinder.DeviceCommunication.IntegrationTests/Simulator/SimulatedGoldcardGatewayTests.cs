using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Sergin.MeterMinder.DeviceSimulator;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Simulator;

/// <summary>Drives one simulated Goldcard DCU with a raw TCP peer and the bytes of the vendor document.</summary>
public sealed class SimulatedGoldcardGatewayTests : IDisposable
{
    private const string Number = "GCED90000005";
    private const string FirstMeter = "175800006421";
    private const string SecondMeter = "175800006422";
    private const int HeaderLength = 8;
    private const int ChecksumLength = 2;

    // What the DCU puts on the wire, whatever length the header declares.
    private const int LoginFrameLength = 28;
    private const int HeartbeatFrameLength = 27;

    private const string VendorLogin = "00010001000100120A010C4743454439303030303030350011098ECF";
    private const string VendorHeartbeat = "00010001000100120C010C4743454439303030303030351109DE05";
    private const string VendorPush =
        "00010001000100480F4000000100020209060100630100FF010102031400000000000001D80A0C3137353830303030363432310205090C07E6080F01130F00FFFFC4001180120000060000000012093A";
    private const string LoginAnswer = "0001000100010012AA030C474345443930303030303035000000";
    private const string HeartbeatAnswer = "0001000100010011CC030C4743454439303030303030350000";
    private const string ReadClock = "000100010001000DC0014F00080000010000FF0200";
    private const string ReadMeterClock = "000100010001001CE6000C313735383030303036343231C0014B00080000010000FF0200";
    private const string Release = "00010001000100056203800100";

    // The vendor's confirmation of block 1.
    private const string Confirmation = "0001000100010006104000000100";

    // Exception response: service not allowed, operation not possible.
    private const string Refusal = "D80101";
    private const string Accepted = "A203020100";

    private static readonly TimeSpan patience = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan silence = TimeSpan.FromMilliseconds(300);

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(60));
    private readonly GoldcardRecord record = new();
    private SimulatedGoldcardGateway? gateway;
    private TcpClient? peer;
    private Task? running;

    public SimulatedGoldcardGatewayTests() => listener.Start();

    public void Dispose()
    {
        stop.Cancel();
        try
        {
            running?.Wait(patience, CancellationToken.None);
        }
        catch (AggregateException ex) when (ex.InnerException is OperationCanceledException)
        {
            // The DCU stops by cancellation.
        }

        peer?.Dispose();
        listener.Dispose();
        stop.Dispose();
    }

    /// <summary>Right lengths and no heartbeat in the way, for the tests that are about neither.</summary>
    private static SimulatorGoldcardOptions Quiet() => new() { ShortLengths = false, HeartbeatSeconds = 60 };

    private async Task DialAsync(SimulatorGoldcardOptions options, bool withMeters = true)
    {
        static MeterState NewState() => MeterState.CreateNew(1, 1000, TimeProvider.System);
        gateway = new SimulatedGoldcardGateway(
            Number, NewState(), withMeters ? [(FirstMeter, NewState()), (SecondMeter, NewState())] : [], options, record, TimeProvider.System, NullLogger.Instance);
        await ConnectAsync();
    }

    private async Task ConnectAsync()
    {
        running = gateway!.RunAsync("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, stop.Token);
        peer = await listener.AcceptTcpClientAsync(stop.Token);
        peer.NoDelay = true;
    }

    private async Task LogInAsync(SimulatorGoldcardOptions options, bool withMeters = true)
    {
        await DialAsync(options, withMeters);
        await ReadBytesAsync(LoginFrameLength);
        await SendAsync(LoginAnswer);
    }

    private async Task SendAsync(string hex) => await peer!.GetStream().WriteAsync(Convert.FromHexString(hex), stop.Token);

    private async Task<string> ReadBytesAsync(int count)
    {
        byte[] bytes = new byte[count];
        await peer!.GetStream().ReadExactlyAsync(bytes, stop.Token).AsTask().WaitAsync(patience, stop.Token);
        return Convert.ToHexString(bytes);
    }

    /// <summary>One frame whose header tells its real length; returns its APDU.</summary>
    private async Task<string> ReadApduAsync()
    {
        byte[] header = Convert.FromHexString(await ReadBytesAsync(HeaderLength));
        return await ReadBytesAsync((header[6] << 8) | header[7]);
    }

    private async Task<string> AskAsync(string frame)
    {
        await SendAsync(frame);
        return await ReadApduAsync();
    }

    private async Task AssertSilentAsync()
    {
        await Task.Delay(silence, stop.Token);
        Assert.Equal(0, peer!.Available);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var waited = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(waited.Elapsed < patience, "The condition was not met in time.");
            await Task.Delay(10);
        }
    }

    private static string Frame(string apdu) => $"000100010001{apdu.Length / 2:X4}{apdu}";

    private static string Ascii(string text) => Convert.ToHexString(Encoding.ASCII.GetBytes(text));

    private static string ToMeter(string meter, string apdu) => Frame($"E600{meter.Length:X2}{Ascii(meter)}{apdu}");

    private static string FromMeter(string meter) => $"E700{meter.Length:X2}{Ascii(meter)}";

    /// <summary>LLS without ciphering: logical name context, mechanism 1, an 8-character password.</summary>
    private static string SignInApdu(string password = "12345678")
        => $"6036A1090607608574050801018A0207808B0760857405080201AC0A8008{Ascii(password)}BE10040E01000000065F1F0400001010FFFF";

    private static string Get(string classAndObis) => $"C0014F{classAndObis}0200";

    private async Task SignInAsync() => Assert.Contains(Accepted, await AskAsync(Frame(SignInApdu())), StringComparison.Ordinal);

    [Fact]
    public void Login_heartbeat_and_push_match_the_vendor_bytes()
    {
        byte[] login = GoldcardMessages.Login(Number, 9, shortLength: true);
        byte[] heartbeat = GoldcardMessages.Heartbeat(Number, 9, shortLength: true);

        AssertAllButTheChecksum(VendorLogin, login);
        AssertAllButTheChecksum(VendorHeartbeat, heartbeat);
        Assert.Equal(VendorPush, Convert.ToHexString(GoldcardMessages.Push(1, FirstMeter)));
    }

    private static void AssertAllButTheChecksum(string vendor, byte[] sent)
        => Assert.Equal(vendor[..^(ChecksumLength * 2)] + "0000", Convert.ToHexString(sent));

    [Fact]
    public void Right_lengths_when_ShortLengths_is_off()
    {
        byte[] login = GoldcardMessages.Login(Number, 9, shortLength: false);
        byte[] heartbeat = GoldcardMessages.Heartbeat(Number, 9, shortLength: false);

        Assert.Equal("0014", Convert.ToHexString(login.AsSpan(6, 2)));
        Assert.Equal(20, login.Length - HeaderLength);
        Assert.Equal("0013", Convert.ToHexString(heartbeat.AsSpan(6, 2)));
        Assert.Equal(19, heartbeat.Length - HeaderLength);
    }

    [Fact]
    public async Task Sends_login_first_and_nothing_else_until_it_is_answered()
    {
        await DialAsync(new SimulatorGoldcardOptions { HeartbeatSeconds = 0.05 });

        Assert.Equal(VendorLogin[..^4] + "0000", await ReadBytesAsync(LoginFrameLength));
        await SendAsync(ReadClock);
        await AssertSilentAsync();
        Assert.Equal(0, record.Logins);

        await SendAsync(LoginAnswer);
        Assert.Equal(VendorHeartbeat[..^4] + "0000", await ReadBytesAsync(HeartbeatFrameLength));
        Assert.Equal(1, record.Logins);
    }

    [Fact]
    public async Task Sends_heartbeats_at_the_interval()
    {
        await LogInAsync(new SimulatorGoldcardOptions { HeartbeatSeconds = 0.2 });
        var elapsed = Stopwatch.StartNew();

        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(VendorHeartbeat[..^4] + "0000", await ReadBytesAsync(HeartbeatFrameLength));
            await SendAsync(HeartbeatAnswer);
        }

        Assert.InRange(elapsed.Elapsed, TimeSpan.FromSeconds(0.5), patience);
        await WaitForAsync(() => record.HeartbeatAnswers == 3);
    }

    [Fact]
    public async Task Reads_clock_serial_and_firmware_after_a_password_sign_in()
    {
        await LogInAsync(Quiet());
        await SignInAsync();

        // The vendor's answer: invoke id 4F, an octet string of 12 bytes.
        Assert.StartsWith("C4014F00090C", await AskAsync(ReadClock), StringComparison.Ordinal);
        Assert.Equal($"C4014F00090C{Ascii(Number)}", await AskAsync(Frame(Get("00010000600100FF"))));
        Assert.Equal($"C4014F000905{Ascii("1.0.0")}", await AskAsync(Frame(Get("00010000600109FF"))));
        Assert.Equal(1, record.SignIns);
        Assert.Equal(1, record.MostRequestsAtOnce);

        Assert.StartsWith("63", await AskAsync(Release), StringComparison.Ordinal);
        Assert.Equal(Refusal, await AskAsync(ReadClock));
    }

    [Fact]
    public async Task Wrong_password_is_refused()
    {
        await LogInAsync(Quiet());

        string answer = await AskAsync(Frame(SignInApdu("12345679")));

        Assert.StartsWith("61", answer, StringComparison.Ordinal);
        Assert.DoesNotContain(Accepted, answer, StringComparison.Ordinal);
        Assert.Equal(1, record.RefusedSignIns);
        Assert.Equal(0, record.SignIns);
        Assert.Equal(Refusal, await AskAsync(ReadClock));
        await SignInAsync();
    }

    [Fact]
    public async Task Request_before_the_sign_in_is_refused()
    {
        await LogInAsync(Quiet());

        Assert.Equal(Refusal, await AskAsync(ReadClock));
        Assert.Equal(FromMeter(FirstMeter) + Refusal, await AskAsync(ReadMeterClock));
        Assert.Equal(2, record.RefusedRequests);
    }

    [Fact]
    public async Task Prefixed_request_reaches_the_meter_after_one_unprefixed_sign_in()
    {
        await LogInAsync(Quiet());
        await SignInAsync();

        Assert.StartsWith(FromMeter(FirstMeter) + "C4014B00090C", await AskAsync(ReadMeterClock), StringComparison.Ordinal);
        foreach (string meter in new[] { FirstMeter, SecondMeter })
        {
            Assert.Equal(
                $"{FromMeter(meter)}C4014F00090C{Ascii(meter)}", await AskAsync(ToMeter(meter, Get("00010000600100FF"))));
        }

        Assert.Equal(1, record.SignIns);

        // The release ends the sign-in for the meters too.
        await AskAsync(Release);
        Assert.Equal(FromMeter(FirstMeter) + Refusal, await AskAsync(ReadMeterClock));
    }

    [Fact]
    public async Task Prefixed_sign_in_gets_no_answer_and_is_counted()
    {
        await LogInAsync(Quiet());

        await SendAsync(ToMeter(FirstMeter, SignInApdu()));

        Assert.Equal(Refusal, await AskAsync(ReadClock));
        Assert.Equal(2, record.RefusedRequests);
        Assert.Equal(0, record.SignIns);
    }

    [Fact]
    public async Task Second_sign_in_is_accepted_while_signed_in()
    {
        await LogInAsync(Quiet());
        await SignInAsync();

        await SignInAsync();

        Assert.Equal(2, record.SignIns);
        Assert.StartsWith(FromMeter(FirstMeter) + "C4014B00", await AskAsync(ReadMeterClock), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_meter_address_gets_no_answer_and_is_counted()
    {
        await LogInAsync(Quiet());
        await SignInAsync();

        await SendAsync(ToMeter("175800009999", Get("00080000010000FF")));

        // The next answer is that of the next request.
        Assert.StartsWith("C4014F00", await AskAsync(ReadClock), StringComparison.Ordinal);
        Assert.Equal(1, record.RefusedRequests);
    }

    [Fact]
    public async Task Silent_meter_gets_no_answer_and_the_next_meter_does()
    {
        SimulatorGoldcardOptions options = Quiet();
        options.SilentMeters = 1;
        await LogInAsync(options);
        await SignInAsync();

        await SendAsync(ReadMeterClock);

        Assert.StartsWith(FromMeter(SecondMeter), await AskAsync(ToMeter(SecondMeter, Get("00080000010000FF"))), StringComparison.Ordinal);
        Assert.Equal(0, record.RefusedRequests);
    }

    [Fact]
    public async Task Delay_holds_back_the_dcus_own_answer_and_its_meters_but_not_the_sign_in()
    {
        SimulatorGoldcardOptions options = Quiet();
        options.ResponseDelayMilliseconds = 60_000;
        await LogInAsync(options);
        await SignInAsync();

        // Read for each answer, so a test can change it while the DCU is connected.
        options.ResponseDelayMilliseconds = 300;
        var elapsed = Stopwatch.StartNew();
        await SendAsync(ReadClock);
        await SendAsync(ReadMeterClock);

        Assert.StartsWith("C4014F00", await ReadApduAsync(), StringComparison.Ordinal);
        Assert.True(elapsed.ElapsedMilliseconds >= 250);
        Assert.StartsWith(FromMeter(FirstMeter), await ReadApduAsync(), StringComparison.Ordinal);
        Assert.True(elapsed.ElapsedMilliseconds >= 500);
        Assert.Equal(2, record.MostRequestsAtOnce);
    }

    [Fact]
    public async Task Heartbeat_and_push_come_before_each_answer_when_asked_for()
    {
        SimulatorGoldcardOptions options = Quiet();
        options.HeartbeatDuringReads = true;
        options.PushDuringReads = true;
        await LogInAsync(options);

        foreach (string request in new[] { Frame(SignInApdu()), ReadClock, ReadMeterClock })
        {
            Assert.StartsWith("0C010C", await AskAsync(request), StringComparison.Ordinal);
            Assert.Equal(VendorPush[(HeaderLength * 2)..], await ReadApduAsync());
            Assert.Matches("^(61|C4|E7)", await ReadApduAsync());
        }

        Assert.Equal(3, record.PushesSent);
    }

    [Fact]
    public async Task Unconfirmed_push_is_repeated_at_the_next_heartbeat()
    {
        SimulatorGoldcardOptions options = Quiet();
        options.HeartbeatSeconds = 0.3;
        options.PushDuringReads = true;
        await LogInAsync(options);

        // A heartbeat, and a push with it, may come around the answer on a slow machine; what counts is what follows the next one.
        await SendAsync(Frame(SignInApdu()));
        await ReadUntilAsync("61");
        await AssertPushFollowsAHeartbeatAsync();
        Assert.InRange(record.PushesSent, 2, int.MaxValue);
        Assert.Equal(0, record.Confirmations);

        await SendAsync(Confirmation);
        await WaitForAsync(() => record.Confirmations == 1);

        // Takes what was already on its way. From then on a heartbeat follows a heartbeat.
        await ReadUntilAsync("0C");
        if (!(await ReadApduAsync()).StartsWith("0C", StringComparison.Ordinal))
        {
            Assert.StartsWith("0C", await ReadApduAsync(), StringComparison.Ordinal);
            Assert.StartsWith("0C", await ReadApduAsync(), StringComparison.Ordinal);
        }

        // The next push is the next block.
        await SendAsync(ReadClock);
        Assert.StartsWith("0F40000002", await ReadUntilAsync("0F"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("104000000200")]
    [InlineData("1040000001")]
    [InlineData("104000000101")]
    [InlineData("10400000010000")]
    [InlineData("0F4000000100")]
    public async Task Push_is_repeated_after_anything_but_its_own_confirmation(string apdu)
    {
        SimulatorGoldcardOptions options = Quiet();
        options.HeartbeatSeconds = 0.3;
        options.PushDuringReads = true;
        await LogInAsync(options);
        await SendAsync(Frame(SignInApdu()));
        await ReadUntilAsync("61");

        await SendAsync(Frame(apdu));
        await WaitForAsync(() => record.Confirmations == 1);

        // The first may have been on its way already.
        await AssertPushFollowsAHeartbeatAsync();
        await AssertPushFollowsAHeartbeatAsync();
    }

    [Fact]
    public async Task Redial_needs_a_new_sign_in_and_sends_the_unconfirmed_push_again()
    {
        SimulatorGoldcardOptions options = Quiet();
        options.HeartbeatSeconds = 0.3;
        options.PushDuringReads = true;
        await LogInAsync(options);
        await SendAsync(Frame(SignInApdu()));
        await ReadUntilAsync("61");
        options.PushDuringReads = false;

        peer!.Dispose();
        await running!.WaitAsync(patience, stop.Token);
        await ConnectAsync();
        await ReadBytesAsync(LoginFrameLength);
        await SendAsync(LoginAnswer);

        await SendAsync(ReadClock);
        Assert.Equal(Refusal, await ReadUntilAsync("D8"));
        await AssertPushFollowsAHeartbeatAsync();
        await SendAsync(Frame(SignInApdu()));
        Assert.Contains(Accepted, await ReadUntilAsync("61"), StringComparison.Ordinal);
        await SendAsync(ReadMeterClock);
        await ReadUntilAsync(FromMeter(FirstMeter) + "C4");
        Assert.Equal(2, record.Logins);
        Assert.Equal(2, record.SignIns);
    }

    [Fact]
    public async Task Login_and_heartbeat_answers_with_another_number_are_dropped()
    {
        await LogInAsync(Quiet());

        await SendAsync(LoginAnswer.Replace(Ascii(Number), Ascii("GCED90000006"), StringComparison.Ordinal));
        await SendAsync(HeartbeatAnswer.Replace(Ascii(Number), Ascii("GCED90000006"), StringComparison.Ordinal));

        await SignInAsync();
        Assert.Equal(1, record.Logins);
        Assert.Equal(0, record.HeartbeatAnswers);
        Assert.Equal(0, record.RefusedRequests);
    }

    private async Task AssertPushFollowsAHeartbeatAsync()
    {
        await ReadUntilAsync("0C");
        Assert.Equal(VendorPush[(HeaderLength * 2)..], await ReadApduAsync());
    }

    private async Task<string> ReadUntilAsync(string start)
    {
        for (int i = 0; i < 10; i++)
        {
            string apdu = await ReadApduAsync();
            if (apdu.StartsWith(start, StringComparison.Ordinal))
            {
                return apdu;
            }
        }

        throw new InvalidOperationException($"No frame starts with {start}.");
    }

    [Fact]
    public async Task Setting_the_clock_changes_the_next_read()
    {
        await LogInAsync(Quiet());
        await SignInAsync();

        // 2030-05-06 (a Monday) 07:08:09, deviation 0.
        const string setClock = "C1014F00080000010000FF0200090C07EE05060107080900000000";
        Assert.Equal("C5014F00", await AskAsync(Frame(setClock)));

        Assert.StartsWith("C4014F00090C07EE0506010708", await AskAsync(ReadClock), StringComparison.Ordinal);

        // The meters keep their own clocks.
        Assert.DoesNotContain("090C07EE", await AskAsync(ReadMeterClock), StringComparison.Ordinal);
    }

    // From here on: the objects only a Goldcard DCU has. "Section" is a section of the vendor document.
    private const string MeterOne = "0205090C313735383030303036343231" + "0600000006160A1601" + "09083132333435363738";
    private const string MeterTwo = "0205090C313735313030303030363131" + "0600000002160A1602" + "0103"
        + "020216000910000102030405060708090A0B0C0D0E0F" + "020216020910D0D1D2D3D4D5D6D7D8D9DADBDCDDDEDF" + "0202160109100F0E0D0C0B0A09080706050403020100";
    private const string SetMeters = "C1014900010000603601FF02000102" + MeterOne + MeterTwo;
    private const string GetMeters = "C0014100010000603601FF0200";
    private const string DeleteMeters = "C3014300010000603200FF810102020A0C3137353830303030363432310A0C313735313030303030363131";
    private const string GetTopology = "C00142000100016001BBFF0200";
    private const string Reboot = "C3014500010000603200FF8B0100";

    /// <summary>Signed in to a DCU whose meter list is empty.</summary>
    private async Task StartEmptyAsync()
    {
        await LogInAsync(Quiet(), withMeters: false);
        await SignInAsync();
    }

    // Sections 5.2.3.2 to 5.2.3.4.
    [Fact]
    public async Task Meter_list_is_written_read_and_deleted()
    {
        await StartEmptyAsync();
        Assert.Equal("C40141000100", await AskAsync(Frame(GetMeters)));

        Assert.Equal("C5014900", await AskAsync(Frame(SetMeters)));
        Assert.Equal("C40141000102" + MeterOne + MeterTwo, await AskAsync(Frame(GetMeters)));

        // The same meters again are not two more.
        Assert.Equal("C5014900", await AskAsync(Frame(SetMeters)));
        Assert.Equal("C40141000102" + MeterOne + MeterTwo, await AskAsync(Frame(GetMeters)));

        Assert.Equal("C7014300", await AskAsync(Frame(DeleteMeters)));
        Assert.Equal("C40141000100", await AskAsync(Frame(GetMeters)));

        // Both are unknown now.
        Assert.NotEqual("C7014300", await AskAsync(Frame(DeleteMeters)));
    }

    [Fact]
    public async Task Meter_list_starts_with_the_meters_behind_it()
    {
        await LogInAsync(Quiet());
        await SignInAsync();

        string list = await AskAsync(Frame(GetMeters));

        Assert.StartsWith("C40141000102", list, StringComparison.Ordinal);
        Assert.Contains(Ascii(FirstMeter), list, StringComparison.Ordinal);
        Assert.Contains(Ascii(SecondMeter), list, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("01020205")]
    [InlineData("0101020109083132333435363738")]
    [InlineData("0A0131")]
    [InlineData("")]
    public async Task Malformed_meter_list_is_refused_and_changes_nothing(string value)
    {
        await StartEmptyAsync();

        Assert.Equal("C501490C", await AskAsync(Frame("C1014900010000603601FF0200" + value)));

        Assert.Equal("C40141000100", await AskAsync(Frame(GetMeters)));
    }

    // Section 5.2.6.2.
    [Fact]
    public async Task Topology_is_the_documents()
    {
        await StartEmptyAsync();

        Assert.Equal(
            "C40142000103"
            + "02080A0B39323130303031363132371202000A08313030303033373011C0110117FFFFFFFF17FFFFFFFF1100"
            + "02080A0B39323130303031363133351203000A08313030303033373011B5110117FFFFFFFF17FFFFFFFF1100"
            + "02080A0B39323130303032333437391204000A0B393231303030313631333511CE110117FFFFFFFF17FFFFFFFF1100",
            await AskAsync(Frame(GetTopology)));
    }

    // Sections 5.2.7.3 and 5.2.7.4.
    [Fact]
    public async Task Log_url_is_kept_and_an_upload_recorded()
    {
        const string url = "0A17687474703A2F2F31302E3130312E312E38323A38303830";
        await StartEmptyAsync();

        Assert.Equal("C5014600", await AskAsync(Frame("C1014600310000190800FF0600" + url)));
        Assert.Equal("C4014600" + url, await AskAsync(Frame("C0014600310000190800FF0600")));
        Assert.Equal("C701440000", await AskAsync(Frame("C3014400310000190800FF01011101")));

        Assert.Equal([1], record.LogUploads);
        Assert.NotEqual("C701440000", await AskAsync(Frame("C3014400310000190800FF01011110")));
        Assert.Single(record.LogUploads);
    }

    // Section 5.2.8.1.
    [Fact]
    public async Task Stored_rows_are_those_of_one_meter_within_the_range()
    {
        await LogInAsync(Quiet());
        await SignInAsync();
        DateTime today = DateTime.UtcNow.Date;

        string all = await AskAsync(Frame(Rows(FirstMeter, today.AddDays(-5), today.AddDays(2))));
        string yesterday = await AskAsync(Frame(Rows(FirstMeter, today.AddDays(-1), today.AddSeconds(-1))));
        string future = await AskAsync(Frame(Rows(FirstMeter, today.AddDays(5), today.AddDays(6))));
        string unknown = await AskAsync(Frame(Rows("64601013", today.AddDays(-5), today.AddDays(2))));

        Assert.StartsWith("C4018100010C0203", all, StringComparison.Ordinal);
        Assert.Contains(Ascii(FirstMeter), all, StringComparison.Ordinal);
        Assert.DoesNotContain(Ascii(SecondMeter), all, StringComparison.Ordinal);
        Assert.StartsWith("C401810001060203", yesterday, StringComparison.Ordinal);
        Assert.Equal(("C40181000100", "C40181000100"), (future, unknown));
        Assert.InRange(all.Length / 2, 1, 1024);
    }

    // Section 7.2.2: record, meter, time and event code side by side.
    [Fact]
    public async Task Stored_events_are_flat_rows_of_four_values()
    {
        await LogInAsync(Quiet());
        await SignInAsync();
        DateTime today = DateTime.UtcNow.Date;

        string events = await AskAsync(Frame(
            Rows(FirstMeter, today.AddDays(-5), today.AddDays(2)).Replace("0100630100FF", "0000636204FF", StringComparison.Ordinal)));

        string row = $"02041400000000000000010A{FirstMeter.Length:X2}{Ascii(FirstMeter)}090C";
        Assert.StartsWith("C4018100010C" + row, events, StringComparison.Ordinal);
        Assert.Equal("06", events.Substring("C4018100010C".Length + row.Length + 24, 2));
    }

    [Fact]
    public async Task Stored_rows_need_the_selection()
    {
        await StartEmptyAsync();

        Assert.Equal("C401810103", await AskAsync(Frame("C0018100070100630100FF0200")));
    }

    private static string Rows(string meter, DateTime from, DateTime to)
        => $"C0018100070100630100FF0201030204{Of(from)}{Of(to)}".Replace("[meter]", $"0A{meter.Length:X2}{Ascii(meter)}", StringComparison.Ordinal);

    private static string Of(DateTime at)
        => $"[meter]090C{at.Year:X4}{at.Month:X2}{at.Day:X2}FF{at.Hour:X2}{at.Minute:X2}{at.Second:X2}008000FF";

    [Fact]
    public async Task Image_moves_from_started_to_verified_to_activated()
    {
        const string image = "001200802C0000FF";
        await StartEmptyAsync();
        async Task<string> StatusAsync() => (await AskAsync(Frame($"C00147{image}0600")))[8..];

        Assert.Equal("1600", await StatusAsync());
        Assert.NotEqual("C701470000", await AskAsync(Frame($"C30147{image}03010F00")));
        Assert.Equal("C701470000", await AskAsync(Frame($"C30147{image}010102020905312E312E300600010000")));
        Assert.Equal("1601", await StatusAsync());
        Assert.Equal("C701470000", await AskAsync(Frame($"C30147{image}03010F00")));
        Assert.Equal("1603", await StatusAsync());
        Assert.Equal("C701470000", await AskAsync(Frame($"C30147{image}04010F00")));
        Assert.Equal("1606", await StatusAsync());
    }

    [Fact]
    public async Task Reboot_hangs_up_and_the_dcu_keeps_its_meter_list()
    {
        await StartEmptyAsync();
        await AskAsync(Frame(SetMeters));

        Assert.Equal("C701450000", await AskAsync(Frame(Reboot)));

        Assert.Equal(0, await peer!.GetStream().ReadAsync(new byte[1], stop.Token));
        await running!.WaitAsync(patience, stop.Token);
        Assert.Equal(1, record.Reboots);

        peer.Dispose();
        await ConnectAsync();
        await ReadBytesAsync(LoginFrameLength);
        await SendAsync(LoginAnswer);
        Assert.Equal(Refusal, await AskAsync(Frame(GetMeters)));
        await SignInAsync();
        Assert.Equal("C40141000102" + MeterOne + MeterTwo, await AskAsync(Frame(GetMeters)));
    }

    [Theory]
    [InlineData(SetMeters)]
    [InlineData(GetMeters)]
    [InlineData(DeleteMeters)]
    [InlineData(GetTopology)]
    [InlineData(Reboot)]
    [InlineData("C3014400310000190800FF01011101")]
    public async Task Goldcard_objects_need_a_sign_in(string apdu)
    {
        await LogInAsync(Quiet());

        Assert.Equal(Refusal, await AskAsync(Frame(apdu)));

        Assert.Equal((1, 0, 0), (record.RefusedRequests, record.Reboots, record.LogUploads.Count));
    }

    // The document gives deleting by type two numbers, so the simulator takes neither.
    [Theory]
    [InlineData("86")]
    [InlineData("88")]
    public async Task Delete_by_type_is_refused(string method)
    {
        await StartEmptyAsync();
        await AskAsync(Frame(SetMeters));

        Assert.DoesNotMatch("^C7014400", await AskAsync(Frame($"C3014400010000603200FF{method}01160A")));

        Assert.StartsWith("C40141000102", await AskAsync(Frame(GetMeters)), StringComparison.Ordinal);
    }
}
