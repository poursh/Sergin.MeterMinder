using System.Net;
using System.Net.Sockets;
using Sergin.Dlms.Connections;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.EndToEnd;

/// <summary>A gateway (DCU) dials in: it is identified by its own push and read, whatever its meters push through it.</summary>
public class GatewayFirstContactTests
{
    private const uint FirstMeter = 10_001_001;
    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);
    private static readonly string gateway = ConnectorAndFleet.GatewayNameOf(1);
    private static readonly string meter = ConnectorAndFleet.NameOf(FirstMeter);

    [Fact]
    public async Task Gateway_is_identified_and_read_without_energy()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGatewayAsync(2);

        await AssertTheGatewayIsReadAsync(system);
    }

    // The copy of its model has not arrived, or says meter: the energy it does not have is asked for.
    [Fact]
    public async Task Gateway_taken_for_a_meter_fails_with_a_hint_at_its_model()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddReady(gateway);
        await system.AddFleetAsync(0, registerReady: false, simulator: new() { ["Gateways:Count"] = "1", ["Gateways:MetersPerGateway"] = "1" });

        await system.WaitForAsync(online => online.Failures.Count == 1, wait);

        DeviceFailure failure = Assert.Single(system.OnlineDevices.Failures);
        Assert.Equal((gateway, "associate-and-read"), (failure.LogicalDeviceName, failure.Step));
        Assert.Contains("no active energy", failure.Error, StringComparison.Ordinal);
        Assert.Contains("model", failure.Error, StringComparison.Ordinal);
    }

    // Review Focus 3. The Pending one stands for a meter whose address is not entered yet.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Forwarded_meter_push_first_still_identifies_the_gateway(bool meterReady)
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGatewayAsync(1, new() { ["Gateways:PushMetersFirst"] = "true" }, metersReady: meterReady);

        await AssertTheGatewayIsReadAsync(system);

        Assert.Null(system.Profiles.HighestPushCounter(meter));
    }

    [Fact]
    public async Task Forwarded_push_during_a_read_does_not_break_it()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGatewayAsync(1, new() { ["Gateways:PushMetersDuringReads"] = "true" });

        await AssertTheGatewayIsReadAsync(system);

        Assert.Null(system.Profiles.HighestPushCounter(meter));
    }

    [Fact]
    public async Task Registered_meter_that_dials_directly_is_not_accepted()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(new() { ["Sergin:Connector:IdentificationTimeoutSeconds"] = "1" });
        system.Profiles.AddBehindGateway(meter, gateway, SimulatedGateway.AddressOf(FirstMeter));
        var identity = new MeterIdentity("SRG", 90, MeterType.SinglePhase, 7, 2026, FirstMeter);
        var server = new SimulatedMeterServer(
            identity, MeterState.CreateNew(FirstMeter, 1000, TimeProvider.System),
            new MeterSecurity(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), TimeProvider.System);
        using var socket = new TcpClient();
        await socket.ConnectAsync(IPAddress.Loopback, system.Port);

        await socket.GetStream().WriteAsync(server.ConnectivityPushMessages().Single());
        int answered = await socket.GetStream().ReadAsync(new byte[16]).AsTask().WaitAsync(wait);

        Assert.Equal(0, answered);
        Assert.Equal(0, system.OnlineDevices.OnlineCount);
        Assert.Null(system.Profiles.HighestPushCounter(meter));
    }

    // What the daily read of a gateway's meters builds on: the same steps, through the gateway's connection.
    [Fact]
    public async Task Meter_behind_the_gateway_is_read_over_the_gateways_connection()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGatewayAsync(2);
        await AssertTheGatewayIsReadAsync(system);
        (DeviceConnection connection, DateTime connectedAtUtc) = Connection(system);
        DeviceEndpoint endpoint = await EndpointAsync(system);

        bool read = await system.MeterReader.ReadAsync(endpoint, connection, connectedAtUtc, CancellationToken.None);

        Assert.True(read);
        Assert.Empty(system.OnlineDevices.Failures);
        DeviceReading reading = Assert.Single(system.OnlineDevices.LastReadings, r => r.LogicalDeviceName == meter);
        Assert.Equal("10001001", reading.SerialNumber);
        Assert.NotNull(reading.EnergyWh);
        Assert.Single(system.Profiles.Firmwares, f => f.ProfileId == endpoint.ProfileId);
        Assert.Equal([gateway], system.OnlineDevices.ConnectedNames);
    }

    [Fact]
    public async Task Meter_of_a_gateway_that_hung_up_fails_at_the_read()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGatewayAsync(1);
        await AssertTheGatewayIsReadAsync(system);
        (DeviceConnection connection, DateTime connectedAtUtc) = Connection(system);
        await system.StopFleetsAsync();
        await system.WaitForAsync(online => online.OnlineCount == 0, wait);

        bool read = await system.MeterReader.ReadAsync(await EndpointAsync(system), connection, connectedAtUtc, CancellationToken.None);

        Assert.False(read);
        DeviceFailure failure = Assert.Single(system.OnlineDevices.Failures);
        Assert.Equal((meter, "associate-and-read"), (failure.LogicalDeviceName, failure.Step));
        Assert.Equal("The connection of the meter's gateway is closed.", failure.Error);
    }

    private static async Task AssertTheGatewayIsReadAsync(ConnectorAndFleet system)
    {
        await system.WaitForAsync(_ => system.Profiles.Firmwares.Count == 1, wait);

        DeviceReading reading = Assert.Single(system.OnlineDevices.LastReadings);
        Assert.Equal(gateway, reading.LogicalDeviceName);
        Assert.Equal("00000001", reading.SerialNumber);
        Assert.InRange(reading.MeterClock, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Null(reading.EnergyWh);
        (Guid profileId, DeviceReading recorded) = Assert.Single(system.Profiles.Reads);
        Assert.Same(reading, recorded);
        Assert.Equal((profileId, "1.0.0"), system.Profiles.Firmwares.Select(f => (f.ProfileId, f.Raw)).Single());
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.Equal([gateway], system.OnlineDevices.ConnectedNames);
    }

    private static (DeviceConnection Connection, DateTime ConnectedAtUtc) Connection(ConnectorAndFleet system)
    {
        Assert.True(system.OnlineDevices.TryGetConnected(gateway, out DeviceConnection? connection, out DateTime connectedAtUtc));
        return (connection, connectedAtUtc);
    }

    private static async Task<DeviceEndpoint> EndpointAsync(ConnectorAndFleet system)
    {
        DeviceEndpoint? endpoint = await system.Profiles.FindReadyAsync(
            new MeterIdentity("SRG", 90, MeterType.SinglePhase, 7, 2026, FirstMeter).SystemTitle, CancellationToken.None);
        Assert.NotNull(endpoint);
        return endpoint;
    }
}
