using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.Dlms;
using Sergin.Dlms.Connections;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Cosem.Apdu.Requests;
using Sergin.Dlms.Cosem.Asn;
using Sergin.Dlms.Cosem.Models;
using Sergin.Dlms.Protocols.Wrapper;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Simulator;

public sealed class SimulatedGatewayTests : IDisposable
{
    private const uint FirstMeter = 10_001_001;
    private const uint SecondMeter = 10_001_002;
    private const int FirstApduByte = 8;
    private const byte AssociationResponse = 0x61;

    private static readonly TimeSpan patience = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan silence = TimeSpan.FromMilliseconds(500);
    private static readonly MeterSecurity security = new(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey);
    private static readonly MeterIdentity identity = new("SRG", 90, MeterType.Gateway, 7, 2026, 1);

    // An association request of the public client: no security, so its bytes are the same every time.
    private static readonly byte[] associationRequest = Convert.FromHexString("601DA109060760857405080101BE10040E01000000065F1F04000010100400");

    private readonly RawHes hes = new();
    private readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(60));
    private Task? running;

    public void Dispose()
    {
        stop.Cancel();
        try
        {
            running?.Wait(patience, CancellationToken.None);
        }
        catch (AggregateException ex) when (ex.InnerException is OperationCanceledException)
        {
            // The gateway stops by cancellation.
        }
        hes.Dispose();
        stop.Dispose();
    }

    private static MeterIdentity MeterOf(uint serial) => new("SRG", 90, MeterType.SinglePhase, 7, 2026, serial);

    private static MeterState StateOf(uint serial)
    {
        var state = MeterState.CreateNew(serial, 1000, TimeProvider.System);
        state.InstallationPushSent = true;
        return state;
    }

    private static SimulatedGateway Gateway(SimulatorGatewayOptions? options = null)
        => new(
            identity, StateOf(1), [(MeterOf(FirstMeter), StateOf(FirstMeter)), (MeterOf(SecondMeter), StateOf(SecondMeter))],
            security, TimeProvider.System, NullLogger.Instance, options ?? new SimulatorGatewayOptions());

    /// <summary>Starts a gateway with two meters and takes its pushes off the connection.</summary>
    private async Task<IReadOnlyList<byte[]>> StartAsync(SimulatorGatewayOptions? options = null)
    {
        running = Gateway(options).RunAsync("127.0.0.1", hes.Port, stop.Token);
        await hes.AcceptAsync();
        return await hes.ReadFramesAsync(options?.PushMetersFirst == true ? 2 : 1, patience);
    }

    private static byte[] OwnRequest() => WrapperFrame.Build(16, 1, associationRequest);

    private static byte[] RequestTo(byte[] address) => WrapperFrame.Build(16, 1, [0xE6, 0, (byte)address.Length, .. address, .. associationRequest]);

    private async Task<byte[]> AskAsync(byte[] address, TimeSpan timeout)
    {
        using DeviceConnection view = hes.Connection.OpenGatewayView("meter", new GatewayAddress(0, address), timeout);
        return await view.SendAndWaitForResponse(RequestTo(address), stop.Token);
    }

    private async Task AssertTheGatewayAnswersAsync()
    {
        byte[] answer = await hes.Connection.SendAndWaitForResponse(OwnRequest(), stop.Token).WaitAsync(patience, stop.Token);
        Assert.Equal(AssociationResponse, answer[FirstApduByte]);
    }

    private static GetRequestNormal Get(ushort classId, string obis)
        => new(new Unsigned8("C1"), new CosemAttributeDescriptor((Unsigned16)classId, ObisCodeOctetString.CreateFromObjectId(obis), (Integer8)2));

    private static string TextOf(ResponseResult response)
        => Encoding.ASCII.GetString(Convert.FromHexString(RawHes.DataOf(response.Responses[0]).Hex));

    [Fact]
    public async Task Gateway_answers_its_own_unprefixed_request()
    {
        IReadOnlyList<byte[]> pushes = await StartAsync();
        Assert.Equal("SRG2000700000001", RawHes.FirstOctetStringOfPush(pushes[0], identity.SystemTitle));
        await AssertTheGatewayAnswersAsync();

        using DeviceContext context = hes.CreateContext();
        Result<ResponseResult[]> result = await context.SendRequestAsync(
            [Get(1, "0-0:96.1.0*255"), Get(1, "1-0:0.2.0*255"), Get(8, "0-0:1.0.0*255"), Get(3, "1-0:1.8.0*255"), Get(70, "0-0:96.3.10*255")], stop.Token);

        Assert.True(result.IsSuccessfull, result.ErrorReason?.ErrorMessage);
        Assert.Equal("00000001", TextOf(result.Data[0]));
        Assert.Equal("1.0.0", TextOf(result.Data[1]));
        Assert.Equal("OctetString", RawHes.DataOf(result.Data[2].Responses[0]).Type);
        Assert.Contains("DataAccessError", result.Data[3].Responses[0], StringComparison.Ordinal);
        Assert.Contains("DataAccessError", result.Data[4].Responses[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prefixed_request_reaches_the_meter_and_the_answer_has_the_E7_prefix()
    {
        await StartAsync();

        byte[] answer = await AskAsync([0x00, 0x98, 0x9A, 0x69], patience);

        // From the meter's logical device 1 to the public client 16, then the prefix and the meter's association response.
        Assert.Equal("000100010010", Convert.ToHexString(answer[..6]));
        Assert.Equal(answer.Length - FirstApduByte, (answer[6] << 8) | answer[7]);
        Assert.Equal("E7000400989A6961", Convert.ToHexString(answer[FirstApduByte..(FirstApduByte + 8)]));
    }

    [Fact]
    public async Task Ciphered_reads_reach_the_addressed_meter()
    {
        await StartAsync();

        foreach (uint serial in new[] { FirstMeter, SecondMeter })
        {
            byte[] address = SimulatedGateway.AddressOf(serial);
            var configuration = new DeviceConfiguration(TestKeys.HesSystemTitle)
            {
                DeviceId = "meter",
                WrapperSettings = new WrapperSettings { SourceAddress = 1, DestinationAddress = 1 },
                GatewaySettings = new GatewaySettings
                {
                    DeviceId = "gateway",
                    GatewayNegotiatedProtocolSettings = new GatewayNegotiatedProtocolSettings { NetworkId = 0, PhysicalAddress = Convert.ToHexString(address) },
                },
                HightLevelSecuritySettings = new HightLevelSecuritySettings
                {
                    AuthenticationKey = TestKeys.AuthenticationKeyHex,
                    EncryptionKey = TestKeys.EncryptionKeyHex,
                    InvocationCounterObjectId = "0-0:43.1.0*255",
                },
            };
            using DeviceConnection view = hes.Connection.OpenGatewayView("meter", new GatewayAddress(0, address), patience);
            using var context = new DeviceContext(configuration, view);

            Result<ResponseResult[]> result = await context.SendRequestAsync([Get(1, "0-0:96.1.0*255")], stop.Token);

            Assert.True(result.IsSuccessfull, result.ErrorReason?.ErrorMessage);
            Assert.Equal(serial.ToString("D8", CultureInfo.InvariantCulture), TextOf(result.Data[0]));
        }
    }

    [Fact]
    public async Task Unknown_address_is_discarded()
    {
        await StartAsync();

        await Assert.ThrowsAsync<IOException>(() => AskAsync(SimulatedGateway.AddressOf(99), silence));

        await AssertTheGatewayAnswersAsync();
    }

    // The view waits on network 0, the only one the gateway answers from, so an answer to this frame would reach it.
    [Fact]
    public async Task Known_address_on_another_network_is_discarded()
    {
        await StartAsync();
        byte[] address = SimulatedGateway.AddressOf(FirstMeter);
        byte[] request = WrapperFrame.Build(16, 1, [0xE6, 5, (byte)address.Length, .. address, .. associationRequest]);
        using DeviceConnection view = hes.Connection.OpenGatewayView("meter", new GatewayAddress(0, address), silence);

        await Assert.ThrowsAsync<IOException>(() => view.SendAndWaitForResponse(request, stop.Token));

        await AssertTheGatewayAnswersAsync();
    }

    [Fact]
    public async Task Silent_meter_never_answers()
    {
        await StartAsync(new SimulatorGatewayOptions { SilentMeters = 1 });

        await Assert.ThrowsAsync<IOException>(() => AskAsync(SimulatedGateway.AddressOf(FirstMeter), silence));

        byte[] answer = await AskAsync(SimulatedGateway.AddressOf(SecondMeter), patience);
        Assert.Equal(0xE7, answer[FirstApduByte]);
    }

    [Fact]
    public async Task Two_meters_are_served_in_parallel()
    {
        const int delay = 300;
        await StartAsync(new SimulatorGatewayOptions { ResponseDelayMilliseconds = delay });

        // One after the other always takes 600 ms or more, so one try within 500 ms proves that the delays overlap. The other
        // tries are for a machine that is busy, or that runs this code for the first time.
        var limit = TimeSpan.FromMilliseconds(500);
        TimeSpan best = TimeSpan.MaxValue;
        for (int attempt = 0; attempt < 10 && best > limit; attempt++)
        {
            var clock = Stopwatch.StartNew();
            await Task.WhenAll(AskAsync(SimulatedGateway.AddressOf(FirstMeter), patience), AskAsync(SimulatedGateway.AddressOf(SecondMeter), patience));
            best = clock.Elapsed < best ? clock.Elapsed : best;
        }

        Assert.InRange(best, TimeSpan.FromMilliseconds(delay - 20), limit);
    }

    [Fact]
    public async Task One_meter_serves_its_frames_one_after_the_other()
    {
        const int delay = 200;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        running = Gateway(new SimulatorGatewayOptions { ResponseDelayMilliseconds = delay }).RunAsync("127.0.0.1", port, stop.Token);
        using TcpClient client = await listener.AcceptTcpClientAsync(stop.Token);
        NetworkStream stream = client.GetStream();
        await ReadFrameAsync(stream);

        byte[] request = RequestTo(SimulatedGateway.AddressOf(FirstMeter));
        var clock = Stopwatch.StartNew();
        await stream.WriteAsync((byte[])[.. request, .. request], stop.Token);
        await ReadFrameAsync(stream);
        await ReadFrameAsync(stream);

        // A timer may fire a few milliseconds early.
        Assert.True(clock.ElapsedMilliseconds >= 2 * delay - 40, $"Both answers came within {clock.ElapsedMilliseconds} ms.");
    }

    private async Task<byte[]> ReadFrameAsync(NetworkStream stream)
    {
        byte[] header = new byte[FirstApduByte];
        await stream.ReadExactlyAsync(header, stop.Token);
        byte[] apdu = new byte[(header[6] << 8) | header[7]];
        await stream.ReadExactlyAsync(apdu, stop.Token);

        return [.. header, .. apdu];
    }

    [Theory]
    [InlineData("E6")]
    [InlineData("E600")]
    [InlineData("E60004")]
    [InlineData("E6000400989A")]
    [InlineData("E60000601D")]
    [InlineData("E600FF00989A69601D")]
    [InlineData("E6000400989A69")]
    public async Task Malformed_prefix_is_dropped_and_the_connection_stays(string apdu)
    {
        byte[] frame = WrapperFrame.Build(16, 1, Convert.FromHexString(apdu));
        Assert.False(GatewayFrame.TryUnwrap(frame, out _, out _, out _));
        await StartAsync();

        await hes.Connection.SendAsync(frame, stop.Token);

        await AssertTheGatewayAnswersAsync();
        await Assert.ThrowsAsync<TimeoutException>(() => hes.ReadFramesAsync(1, silence));
    }

    [Theory]
    [InlineData("")]
    [InlineData("E6000400989A69DB")]
    [InlineData("DB")]
    public async Task Unreadable_apdu_does_not_end_the_connection(string apdu)
    {
        await StartAsync();

        await hes.Connection.SendAsync(WrapperFrame.Build(16, 1, Convert.FromHexString(apdu)), stop.Token);

        await AssertTheGatewayAnswersAsync();
    }

    [Fact]
    public void Frame_is_unwrapped_and_wrapped_with_its_addresses_kept()
    {
        byte[] request = Convert.FromHexString("0001000100010007" + "E6050210FFC0AA");

        Assert.True(GatewayFrame.TryUnwrap(request, out byte networkId, out byte[] address, out byte[] inner));

        Assert.Equal(5, networkId);
        Assert.Equal("10FF", Convert.ToHexString(address));
        Assert.Equal("0001000100010002C0AA", Convert.ToHexString(inner));
        Assert.Equal("0001000100010007E7050210FFC0AA", Convert.ToHexString(GatewayFrame.WrapResponse(inner, networkId, address)));
    }

    [Fact]
    public async Task Forwarded_meter_push_goes_first_and_has_no_prefix()
    {
        IReadOnlyList<byte[]> pushes = await StartAsync(new SimulatorGatewayOptions { PushMetersFirst = true });

        Assert.Equal(2, pushes.Count);
        Assert.Equal(0xDB, pushes[0][FirstApduByte]);
        Assert.Equal("SRG0010710001001", RawHes.FirstOctetStringOfPush(pushes[0], MeterOf(FirstMeter).SystemTitle));
        Assert.Equal("SRG2000700000001", RawHes.FirstOctetStringOfPush(pushes[1], identity.SystemTitle));
    }

    [Fact]
    public async Task Meter_push_is_forwarded_between_a_request_and_its_answer()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        running = Gateway(new SimulatorGatewayOptions { PushMetersDuringReads = true }).RunAsync("127.0.0.1", port, stop.Token);
        using TcpClient client = await listener.AcceptTcpClientAsync(stop.Token);
        NetworkStream stream = client.GetStream();
        await ReadFrameAsync(stream);

        await stream.WriteAsync(OwnRequest(), stop.Token);

        byte[] push = await ReadFrameAsync(stream);
        Assert.Equal("SRG0010710001001", RawHes.FirstOctetStringOfPush(push, MeterOf(FirstMeter).SystemTitle));
        Assert.Equal(AssociationResponse, (await ReadFrameAsync(stream))[FirstApduByte]);
    }

    [Fact]
    public async Task Closed_socket_ends_the_frames_that_still_wait()
    {
        await StartAsync(new SimulatorGatewayOptions { ResponseDelayMilliseconds = 60_000 });
        await hes.Connection.SendAsync(RequestTo(SimulatedGateway.AddressOf(FirstMeter)), stop.Token);
        await hes.Connection.SendAsync(RequestTo(SimulatedGateway.AddressOf(FirstMeter)), stop.Token);
        await AssertTheGatewayAnswersAsync();

        hes.Connection.Dispose();

        await running!.WaitAsync(patience, stop.Token);
    }

    [Fact]
    public async Task Default_options_start_no_gateway()
    {
        Assert.Equal(0, new SimulatorOptions().Gateways.Count);

        uint[] serials = await SerialsOfAFleetAsync(connections: 1);

        Assert.Equal([10_000_001U], serials);
    }

    [Fact]
    public async Task Fleet_starts_its_gateways_on_one_socket_each_and_saves_every_state()
    {
        uint[] serials = await SerialsOfAFleetAsync(connections: 3, new() { ["Gateways:Count"] = "2", ["Gateways:MetersPerGateway"] = "2" });

        Assert.Equal([1U, 2U, 10_000_001U, 10_001_001U, 10_001_002U, 10_001_003U, 10_001_004U], serials);
    }

    [Fact]
    public async Task Fleet_may_have_no_direct_meter_when_it_has_a_gateway()
    {
        uint[] serials = await SerialsOfAFleetAsync(connections: 1, new() { ["Meters:Count"] = "0", ["Gateways:Count"] = "1", ["Gateways:MetersPerGateway"] = "1" });

        Assert.Equal([1U, 10_001_001U], serials);
    }

    [Theory]
    [InlineData("0", "0")]
    [InlineData("-1", "1")]
    public async Task Wrong_meter_count_fails_start_naming_it(string meters, string gateways)
    {
        using IHost fleet = BuildFleet(1, "unused.json", new() { ["Meters:Count"] = meters, ["Gateways:Count"] = gateways });

        OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => fleet.StartAsync(stop.Token));

        Assert.Contains("Simulator:Meters:Count", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Count", "-1")]
    [InlineData("MetersPerGateway", "-1")]
    [InlineData("ResponseDelayMilliseconds", "-1")]
    [InlineData("SilentMeters", "-1")]
    [InlineData("FirstSerial", "100000000")]
    [InlineData("FirstMeterSerial", "99999999")]
    [InlineData("FirstMeterSerial", "10000001")]
    [InlineData("FirstSerial", "10001005")]
    public async Task Wrong_gateway_option_fails_start_naming_it(string key, string value)
    {
        var settings = new Dictionary<string, string?> { ["Gateways:Count"] = "1", ["Gateways:" + key] = value };
        using IHost fleet = BuildFleet(1, "unused.json", settings);

        OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => fleet.StartAsync(stop.Token));

        Assert.Contains("Simulator:Gateways:" + key, error.Message, StringComparison.Ordinal);
    }

    /// <summary>Runs one meter plus what <paramref name="overrides"/> adds, checks how many sockets it opens, and returns the serials it saved.</summary>
    private static async Task<uint[]> SerialsOfAFleetAsync(int connections, Dictionary<string, string?>? overrides = null)
    {
        string directory = Directory.CreateTempSubdirectory("gateway-").FullName;
        string stateFile = Path.Combine(directory, "state.json");
        using var connector = new TcpListener(IPAddress.Loopback, 0);
        connector.Start();
        var accepted = new List<TcpClient>();
        try
        {
            using IHost fleet = BuildFleet(((IPEndPoint)connector.LocalEndpoint).Port, stateFile, overrides);
            await fleet.StartAsync();
            using (var expiry = new CancellationTokenSource(patience))
            {
                while (accepted.Count < connections)
                {
                    accepted.Add(await connector.AcceptTcpClientAsync(expiry.Token));
                }
            }

            await Task.Delay(silence);
            Assert.False(connector.Pending(), "The fleet opened more sockets than expected.");
            await fleet.StopAsync();

            return [.. new MeterStateStore(stateFile).Load().Keys.Order()];
        }
        finally
        {
            accepted.ForEach(client => client.Dispose());
            Directory.Delete(directory, recursive: true);
        }
    }

    private static IHost BuildFleet(int port, string stateFile, Dictionary<string, string?>? overrides)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Simulator:ConnectorHost"] = "127.0.0.1",
            ["Simulator:ConnectorPort"] = port.ToString(CultureInfo.InvariantCulture),
            ["Simulator:StartupSpreadSeconds"] = "0",
            ["Simulator:RedialDelaySeconds"] = "60",
            ["Simulator:StateFile"] = stateFile,
            ["Simulator:Security:AuthenticationKey"] = TestKeys.AuthenticationKeyHex,
            ["Simulator:Security:EncryptionKey"] = TestKeys.EncryptionKeyHex,
            ["Simulator:Security:MasterKey"] = TestKeys.MasterKeyHex,
            ["Simulator:Meters:Count"] = "1",
        };
        foreach ((string key, string? value) in overrides ?? [])
        {
            settings["Simulator:" + key] = value;
        }

        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddDeviceSimulator(builder.Configuration.GetSection("Simulator"));
        return builder.Build();
    }
}
