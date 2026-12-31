using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Sergin.Dlms;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Cosem.Apdu.Requests;
using Sergin.Dlms.Cosem.Asn;
using Sergin.Dlms.Cosem.Models;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Simulator;

public sealed class SimulatedMeterTests : IDisposable
{
    private static readonly MeterIdentity identity = new("FAR", 12, MeterType.SinglePhase, 7, 2026, 12345678);
    private static readonly MeterSecurity security = new(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey);

    private readonly RawHes hes = new();
    private readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(30));
    private readonly MeterState state = MeterState.CreateNew(12345678, 1000, TimeProvider.System);
    private Task? running;

    public void Dispose()
    {
        stop.Cancel();
        try
        {
            running?.Wait(TimeSpan.FromSeconds(5), CancellationToken.None);
        }
        catch (AggregateException ex) when (ex.InnerException is OperationCanceledException)
        {
            // The meter stops by cancellation.
        }
        hes.Dispose();
        stop.Dispose();
    }

    private async Task StartMeterAsync()
    {
        var meter = new SimulatedMeter(identity, state, security, TimeProvider.System, NullLogger.Instance);
        running = meter.RunAsync("127.0.0.1", hes.Port, stop.Token);
        await hes.AcceptAsync();
    }

    private static GetRequestNormal Get(ushort classId, string obis)
        => new(new Unsigned8("C1"), new CosemAttributeDescriptor((Unsigned16)classId, ObisCodeOctetString.CreateFromObjectId(obis), (Integer8)2));

    [Fact]
    public async Task FirstRun_SendsInstallationThenConnectivityPush_BothCarryingTheLogicalDeviceName()
    {
        await StartMeterAsync();

        IReadOnlyList<byte[]> pushes = await hes.ReadFramesAsync(2, TimeSpan.FromSeconds(5));

        Assert.All(pushes, push => Assert.Equal("FAR0010712345678", RawHes.FirstOctetStringOfPush(push, identity.SystemTitle)));
        Assert.True(state.InstallationPushSent);
    }

    [Fact]
    public async Task SecondRun_SendsOnlyTheConnectivityPush()
    {
        state.InstallationPushSent = true;
        await StartMeterAsync();

        await hes.ReadFramesAsync(1, TimeSpan.FromSeconds(5));

        await Assert.ThrowsAsync<TimeoutException>(() => hes.ReadFramesAsync(1, TimeSpan.FromMilliseconds(500)));
    }

    [Fact]
    public async Task ManagementClient_ReadsClockDeviceIdAndEnergy()
    {
        state.InstallationPushSent = true;
        await StartMeterAsync();
        await hes.ReadFramesAsync(1, TimeSpan.FromSeconds(5));
        using DeviceContext context = hes.CreateContext(readCounterFirst: false);

        Result<ResponseResult[]> result = await context.SendRequestAsync(
            [Get(8, "0-0:1.0.0*255"), Get(1, "0-0:96.1.0*255"), Get(3, "1-0:1.8.0*255")], stop.Token);

        Assert.True(result.IsSuccessfull, result.ErrorReason?.ErrorMessage);
        (string clockType, string clockHex) = RawHes.DataOf(result.Data[0].Responses[0]);
        (_, string serialHex) = RawHes.DataOf(result.Data[1].Responses[0]);
        (_, string energyHex) = RawHes.DataOf(result.Data[2].Responses[0]);

        Assert.Equal("OctetString", clockType);
        Assert.InRange(DlmsClock(clockHex), DateTimeOffset.UtcNow.AddSeconds(-5), DateTimeOffset.UtcNow.AddSeconds(5));
        Assert.Equal("12345678", Encoding.ASCII.GetString(Convert.FromHexString(serialHex)));
        Assert.InRange(long.Parse(energyHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture), 0, (long)state.EnergyWhAt(DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task WrongAuthenticationKey_IsRefused_AndTheMeterKeepsRunning()
    {
        state.InstallationPushSent = true;
        await StartMeterAsync();
        await hes.ReadFramesAsync(1, TimeSpan.FromSeconds(5));

        using (DeviceContext wrong = hes.CreateContext(TestKeys.OtherKeyHex))
        {
            Result<ResponseResult[]> refused = await wrong.SendRequestAsync([Get(8, "0-0:1.0.0*255")], stop.Token);
            Assert.False(refused.IsSuccessfull);
        }

        using DeviceContext right = hes.CreateContext();
        Result<ResponseResult[]> accepted = await right.SendRequestAsync([Get(8, "0-0:1.0.0*255")], stop.Token);
        Assert.True(accepted.IsSuccessfull, accepted.ErrorReason?.ErrorMessage);
    }

    [Fact]
    public async Task InvocationCounters_AreWrittenBackToState()
    {
        state.InstallationPushSent = true;
        uint sent = state.InvocationCounter;
        uint received = state.ReceivedInvocationCounter;
        await StartMeterAsync();
        await hes.ReadFramesAsync(1, TimeSpan.FromSeconds(5));
        using DeviceContext context = hes.CreateContext();

        Result<ResponseResult[]> result = await context.SendRequestAsync([Get(8, "0-0:1.0.0*255")], stop.Token);

        Assert.True(result.IsSuccessfull, result.ErrorReason?.ErrorMessage);
        Assert.True(state.InvocationCounter > sent);
        Assert.True(state.ReceivedInvocationCounter > received);
    }

    private const string DisconnectObis = "0-0:96.3.10.255";
    private const string ClockObis = "0-0:1.0.0.255";

    private async Task<CosemValue> SendAsync(DeviceContext context, CosemOperation operation, ushort classId, string obis, byte index, string? value = null)
    {
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "meter", operation, classId, obis, index, value);
        Result<ResponseResult[]> result = await context.SendRequestAsync(CosemRequestSender.BuildRequest(work, DateTime.UtcNow), stop.Token);
        Assert.True(result.IsSuccessfull, result.ErrorReason?.ErrorMessage);
        ErrorOr.ErrorOr<CosemValue> read = CosemData.Read(Assert.Single(Assert.Single(result.Data).Responses));
        Assert.False(read.IsError, read.IsError ? read.FirstError.Description : null);
        return read.Value;
    }

    private async Task<DeviceContext> ConnectedContextAsync()
    {
        state.InstallationPushSent = true;
        await StartMeterAsync();
        await hes.ReadFramesAsync(1, TimeSpan.FromSeconds(5));
        return hes.CreateContext();
    }

    [Fact]
    public async Task Disconnect_then_get_output_state_false()
    {
        using DeviceContext context = await ConnectedContextAsync();

        CosemValue action = await SendAsync(context, CosemOperation.Action, 70, DisconnectObis, 1, CosemData.Integer(0));
        CosemValue output = await SendAsync(context, CosemOperation.Get, 70, DisconnectObis, 2);
        CosemValue control = await SendAsync(context, CosemOperation.Get, 70, DisconnectObis, 3);

        Assert.Null(action.ResultCode);
        Assert.Equal("false", output.Data!.Attribute("Value")!.Value);
        Assert.Equal("00", control.Data!.Attribute("Value")!.Value);
        Assert.False(state.OutputState);
        Assert.Equal(0, state.ControlState);
    }

    [Fact]
    public async Task Reconnect_restores_connected()
    {
        using DeviceContext context = await ConnectedContextAsync();
        await SendAsync(context, CosemOperation.Action, 70, DisconnectObis, 1, CosemData.Integer(0));

        CosemValue action = await SendAsync(context, CosemOperation.Action, 70, DisconnectObis, 2, CosemData.Integer(0));
        CosemValue output = await SendAsync(context, CosemOperation.Get, 70, DisconnectObis, 2);
        CosemValue control = await SendAsync(context, CosemOperation.Get, 70, DisconnectObis, 3);

        Assert.Null(action.ResultCode);
        Assert.Equal("true", output.Data!.Attribute("Value")!.Value);
        Assert.Equal("01", control.Data!.Attribute("Value")!.Value);
        Assert.True(state.OutputState);
        Assert.Equal(1, state.ControlState);
    }

    [Fact]
    public async Task Set_clock_now_then_get_is_within_2_seconds()
    {
        state.ClockOffset = TimeSpan.FromHours(-5);
        using DeviceContext context = await ConnectedContextAsync();

        CosemValue set = await SendAsync(context, CosemOperation.Set, 8, ClockObis, 2, CosemData.HesTimeNowMarker);
        CosemValue get = await SendAsync(context, CosemOperation.Get, 8, ClockObis, 2);

        Assert.Null(set.ResultCode);
        CosemDateTime read = CosemDateTime.FromBytes(Convert.FromHexString(get.Data!.Attribute("Value")!.Value)).Value;
        Assert.InRange(read.ToUtc()!.Value, DateTime.UtcNow.AddSeconds(-2), DateTime.UtcNow.AddSeconds(2));
        Assert.Equal((short)0, read.DeviationMinutes);
    }

    [Fact]
    public async Task Set_clock_value_with_deviation_minus_210_reads_back_same_bytes()
    {
        using DeviceContext context = await ConnectedContextAsync();
        DateTime local = DateTime.UtcNow.AddMinutes(210);
        byte[] written = new CosemDateTime(local, -210, 0x00).ToBytes();

        CosemValue set = await SendAsync(context, CosemOperation.Set, 8, ClockObis, 2, CosemData.OctetString(written));
        CosemValue get = await SendAsync(context, CosemOperation.Get, 8, ClockObis, 2);

        Assert.Null(set.ResultCode);
        byte[] back = Convert.FromHexString(get.Data!.Attribute("Value")!.Value);

        // The clock keeps running, so the seconds move on; the deviation and clock status bytes are what was written.
        Assert.Equal(written[9..], back[9..]);
        CosemDateTime read = CosemDateTime.FromBytes(back).Value;
        Assert.InRange(read.DateTime, local.AddSeconds(-1), local.AddSeconds(3));
        Assert.InRange(read.ToUtc()!.Value, DateTime.UtcNow.AddSeconds(-2), DateTime.UtcNow.AddSeconds(2));
        Assert.Equal((short)-210, state.ClockDeviationMinutes);
    }

    public static TheoryData<string, byte, byte, short> InvalidClocks => new()
    {
        { "Feb 30", 2, 30, 0 },
        { "Apr 31", 4, 31, 0 },
        { "deviation +841", 6, 15, 841 },
        { "deviation -721", 6, 15, -721 },
    };

    [Theory]
    [MemberData(nameof(InvalidClocks))]
    public async Task Invalid_clock_write_is_refused_and_leaves_the_clock_alone(string reason, byte month, byte day, short deviation)
    {
        using DeviceContext context = await ConnectedContextAsync();
        TimeSpan offset = state.ClockOffset;
        byte[] bad = new CosemDateTime(new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Unspecified), 0, 0).ToBytes();
        bad[2] = month;
        bad[3] = day;
        bad[9] = (byte)(deviation >> 8);
        bad[10] = (byte)deviation;

        CosemValue set = await SendAsync(context, CosemOperation.Set, 8, ClockObis, 2, CosemData.OctetString(bad));
        CosemValue get = await SendAsync(context, CosemOperation.Get, 8, ClockObis, 2);

        Assert.True(set.ResultCode == "ReadWriteDenied", reason);
        Assert.Equal(offset, state.ClockOffset);
        Assert.Equal((short)0, state.ClockDeviationMinutes);
        Assert.Null(get.ResultCode);
    }

    [Fact]
    public async Task Write_to_read_only_attribute_is_refused_with_the_meters_error()
    {
        using DeviceContext context = await ConnectedContextAsync();

        CosemValue set = await SendAsync(context, CosemOperation.Set, 1, "0-0:96.1.0.255", 2, CosemData.OctetString([1, 2]));

        Assert.Equal("ReadWriteDenied", set.ResultCode);
    }

    /// <summary>A DLMS date-time (12 bytes); the simulator always writes deviation 0, so the fields are UTC.</summary>
    private static DateTimeOffset DlmsClock(string hex)
    {
        byte[] b = Convert.FromHexString(hex);
        return new DateTimeOffset((b[0] << 8) | b[1], b[2], b[3], b[5], b[6], b[7], TimeSpan.Zero);
    }
}
