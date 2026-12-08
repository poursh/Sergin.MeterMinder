using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Sergin.Dlms;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Cosem.Apdu.Requests;
using Sergin.Dlms.Cosem.Asn;
using Sergin.Dlms.Cosem.Models;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Simulator;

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

    /// <summary>A DLMS date-time (12 bytes); the simulator always writes deviation 0, so the fields are UTC.</summary>
    private static DateTimeOffset DlmsClock(string hex)
    {
        byte[] b = Convert.FromHexString(hex);
        return new DateTimeOffset((b[0] << 8) | b[1], b[2], b[3], b[5], b[6], b[7], TimeSpan.Zero);
    }
}
