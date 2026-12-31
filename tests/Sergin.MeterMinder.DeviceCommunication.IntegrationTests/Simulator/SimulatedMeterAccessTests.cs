using Gurux.DLMS;
using Gurux.DLMS.Enums;
using Gurux.DLMS.Objects;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Simulator;

public sealed class SimulatedMeterAccessTests
{
    private static readonly MeterIdentity identity = new("FAR", 12, MeterType.SinglePhase, 7, 2026, 12345678);
    private static readonly MeterSecurity security = new(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey);
    private readonly MeterState state = MeterState.CreateNew(12345678, 1000, TimeProvider.System);

    // No Connector code opens the public association, so this drives the server with a Gurux client at the frame level.
    [Fact]
    public void Public_association_cannot_write_the_clock_or_call_disconnect()
    {
        var server = new SimulatedMeterServer(identity, state, security, TimeProvider.System);
        var client = new GXDLMSClient(true, SimulatedMeterServer.PublicClient, 1, Authentication.None, null, InterfaceType.WRAPPER);
        var established = new GXReplyData();
        Exchange(server, client, client.AARQRequest(), established);
        client.ParseAAREResponse(established.Data);
        var clockObject = new GXDLMSClock("0.0.1.0.0.255") { Time = new GXDateTime(DateTime.UtcNow) };
        var disconnectObject = new GXDLMSDisconnectControl("0.0.96.3.10.255");
        TimeSpan offset = state.ClockOffset;

        foreach (byte[] request in new[] { client.Write(clockObject, 2)[0], client.Method(disconnectObject, 1, (sbyte)0, DataType.Int8)[0] })
        {
            var reply = new GXReplyData();
            client.GetData(server.Handle(request)!, reply, new GXReplyData());
            Assert.NotEqual(0, (int)reply.Error);
        }

        Assert.Equal(offset, state.ClockOffset);
        Assert.True(state.OutputState);
    }

    private static void Exchange(SimulatedMeterServer server, GXDLMSClient client, byte[][] requests, GXReplyData reply)
    {
        byte[] answer = server.Handle(requests[0])!;
        client.GetData(answer, reply, new GXReplyData());
    }
}
