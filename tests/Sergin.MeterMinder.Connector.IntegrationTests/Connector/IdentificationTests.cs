using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.Dlms;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Server.Connections;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Connector;

public sealed class IdentificationTests : IDisposable
{
    private static readonly MeterIdentity identity = new("SRG", 90, MeterType.SinglePhase, 7, 2026, 10000001);

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(20));
    private readonly List<IDisposable> owned = [];
    private Task? meterRun;

    public IdentificationTests() => listener.Start();

    public void Dispose()
    {
        stop.Cancel();
        try
        {
            meterRun?.Wait(TimeSpan.FromSeconds(5), CancellationToken.None);
        }
        catch (AggregateException ex) when (ex.InnerException is OperationCanceledException)
        {
            // The meter stops by cancellation.
        }

        owned.ForEach(item => item.Dispose());
        listener.Dispose();
        stop.Dispose();
    }

    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);

    private readonly InMemoryDeviceDirectory directory = new();

    private static ConnectorListenerOptions Options(double identificationTimeoutSeconds = 5) => new()
    {
        IdentificationTimeoutSeconds = identificationTimeoutSeconds,
    };

    private ConnectivityPushIdentifierProvider Provider(ConnectorListenerOptions options, IdentifiedDevices? identified = null)
        => new(directory, identified ?? new IdentifiedDevices(), Microsoft.Extensions.Options.Options.Create(options), NullLogger<ConnectivityPushIdentifierProvider>.Instance);

    private async Task<ClientConnection> AcceptAsync()
    {
        TcpClient client = await listener.AcceptTcpClientAsync(stop.Token);
        var connection = new ClientConnection(client);
        owned.Add(connection);
        return connection;
    }

    private void StartMeter(MeterSecurity security, MeterState state)
    {
        var meter = new SimulatedMeter(identity, state, security, TimeProvider.System, NullLogger.Instance);
        meterRun = meter.RunAsync("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, stop.Token);
    }

    [Fact]
    public async Task Identifier_ReturnsTheLogicalDeviceName_FromTheConnectivityPush()
    {
        directory.AddReady(identity.LogicalDeviceName);
        StartMeter(new(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), MeterState.CreateNew(10000001, 1000, TimeProvider.System));
        ClientConnection connection = await AcceptAsync();

        Result<string> result = await Provider(Options()).GetDeviceIdentifier(connection);

        Assert.True(result.IsSuccessfull, result.ErrorReason?.ErrorMessage);
        Assert.Equal("SRG0010710000001", result.Data);
    }

    [Fact]
    public async Task Identifier_TimesOut_WhenNoPushArrives()
    {
        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, stop.Token);
        ClientConnection connection = await AcceptAsync();

        Result<string> result = await Provider(Options(identificationTimeoutSeconds: 1)).GetDeviceIdentifier(connection).WaitAsync(TimeSpan.FromSeconds(3), stop.Token);

        Assert.False(result.IsSuccessfull);
    }

    [Fact]
    public async Task Identifier_RefusesAPushItCannotDecipher()
    {
        directory.AddReady(identity.LogicalDeviceName);
        StartMeter(new(TestKeys.AuthenticationKey, TestKeys.OtherKey, TestKeys.MasterKey), MeterState.CreateNew(10000001, 1000, TimeProvider.System));
        ClientConnection connection = await AcceptAsync();

        Result<string> result = await Provider(Options()).GetDeviceIdentifier(connection);

        Assert.False(result.IsSuccessfull);
    }

    // A captured push sent again from another socket must not take over the meter.
    [Fact]
    public async Task Identifier_RefusesAReplayedPush()
    {
        var server = new SimulatedMeterServer(identity, MeterState.CreateNew(identity.Serial, 1000, TimeProvider.System), new MeterSecurity(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), TimeProvider.System);
        byte[] captured = server.ConnectivityPushMessages().Single();
        directory.AddReady(identity.LogicalDeviceName);
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var genuine = new TcpClient();
        await genuine.ConnectAsync(IPAddress.Loopback, port, stop.Token);
        ClientConnection first = await AcceptAsync();
        await genuine.GetStream().WriteAsync(captured, stop.Token);
        Result<string> accepted = await Provider(Options()).GetDeviceIdentifier(first);

        using var replay = new TcpClient();
        await replay.ConnectAsync(IPAddress.Loopback, port, stop.Token);
        ClientConnection second = await AcceptAsync();
        await replay.GetStream().WriteAsync(captured, stop.Token);
        Result<string> replayed = await Provider(Options()).GetDeviceIdentifier(second);

        Assert.True(accepted.IsSuccessfull, accepted.ErrorReason?.ErrorMessage);
        Assert.False(replayed.IsSuccessfull);
    }

    [Fact]
    public async Task ConfigurationProvider_BuildsWrapperHlsGmacConfiguration()
    {
        var identified = new IdentifiedDevices();
        directory.AddReady("SRG0010710000001");
        identified.Remember((await directory.FindReadyAsync(identity.SystemTitle, CancellationToken.None))!);
        var provider = new ConnectorDeviceConfigurationProvider(identified);

        DeviceConfiguration configuration = await provider.GetConfig("SRG0010710000001");

        Assert.Equal("SRG0010710000001", configuration.DeviceId);
        Assert.Equal(TestKeys.HesSystemTitle, configuration.SystemTitle);
        Assert.Equal(InterfaceType.Wrapper, configuration.InterfaceType);
        Assert.Equal(1, configuration.WrapperSettings.SourceAddress);
        Assert.Equal(1, configuration.WrapperSettings.DestinationAddress);
        Assert.Equal(TestKeys.AuthenticationKeyHex, configuration.HightLevelSecuritySettings.AuthenticationKey);
        Assert.Equal(TestKeys.EncryptionKeyHex, configuration.HightLevelSecuritySettings.EncryptionKey);
        Assert.Equal("0-0:43.1.0*255", configuration.HightLevelSecuritySettings.InvocationCounterObjectId);
        Assert.True(configuration.IsClient);
    }

    // DLMS meters start their invocation counter at 0: a new meter's first push is accepted, and so is the first push
    // after a key change, which resets the profile's counter to none.
    [Fact]
    public async Task PushWithCounterZero_FromANewMeter_IsAccepted()
    {
        var server = new SimulatedMeterServer(identity, MeterState.CreateNew(identity.Serial, 1000, TimeProvider.System), new MeterSecurity(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), TimeProvider.System);
        directory.AddReady(identity.LogicalDeviceName);
        using var meter = new TcpClient();
        await meter.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port, stop.Token);
        ClientConnection connection = await AcceptAsync();
        await meter.GetStream().WriteAsync(server.ConnectivityPushMessages().Single(), stop.Token);

        Result<string> result = await Provider(Options()).GetDeviceIdentifier(connection);

        Assert.True(result.IsSuccessfull, result.ErrorReason?.ErrorMessage);
        Assert.Equal(0u, directory.HighestPushCounter(identity.LogicalDeviceName));
    }

    [Fact]
    public async Task UnknownSystemTitle_IsRefused()
    {
        StartMeter(new(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), MeterState.CreateNew(10000001, 1000, TimeProvider.System));
        ClientConnection connection = await AcceptAsync();

        Result<string> result = await Provider(Options()).GetDeviceIdentifier(connection);

        Assert.False(result.IsSuccessfull);
        Assert.Contains(Convert.ToHexString(identity.SystemTitle), result.ErrorReason.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PendingProfile_IsRefused()
    {
        directory.AddPending(identity.LogicalDeviceName);
        StartMeter(new(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), MeterState.CreateNew(10000001, 1000, TimeProvider.System));
        ClientConnection connection = await AcceptAsync();

        Result<string> result = await Provider(Options()).GetDeviceIdentifier(connection);

        Assert.False(result.IsSuccessfull);
        Assert.Null(directory.HighestPushCounter(identity.LogicalDeviceName));
    }

    [Fact]
    public async Task AcceptedPush_StoresItsCounter_AndTheEndpointForTheConfiguration()
    {
        directory.AddReady(identity.LogicalDeviceName);
        var identified = new IdentifiedDevices();
        StartMeter(new(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), MeterState.CreateNew(10000001, 1000, TimeProvider.System));
        ClientConnection connection = await AcceptAsync();

        Result<string> result = await Provider(Options(), identified).GetDeviceIdentifier(connection);

        Assert.True(result.IsSuccessfull, result.ErrorReason?.ErrorMessage);
        Assert.NotNull(directory.HighestPushCounter(identity.LogicalDeviceName));
        Assert.True(identified.TryGet(identity.LogicalDeviceName, out DeviceEndpoint? endpoint));
        Assert.Equal(identity.LogicalDeviceName, endpoint.LogicalDeviceName);
    }

    // One meter's unreadable keys refuse that meter alone; the listener carries on with the others.
    [Fact]
    public async Task KeysThatCannotBeRead_RefuseOnlyThatMeter()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        string readable = ConnectorAndFleet.NameOf(10_000_001);
        string unreadable = ConnectorAndFleet.NameOf(10_000_002);
        system.Profiles.AddReady(readable);
        system.Profiles.AddUnreadable(unreadable);

        await system.AddFleetAsync(2, registerReady: false);
        await system.WaitForAsync(online => online.LastReadings.Count == 1, wait);
        await Task.Delay(TimeSpan.FromSeconds(2), stop.Token);

        Assert.Equal(readable, Assert.Single(system.OnlineDevices.LastReadings).LogicalDeviceName);
        Assert.Equal(1, system.OnlineDevices.OnlineCount);
        Assert.Empty(system.OnlineDevices.Failures);
        Assert.Null(system.Profiles.HighestPushCounter(unreadable));
    }

    // The highest push counter is the profile's, not the process's: a restarted Connector still refuses a replay.
    [Fact]
    public async Task ReplayAfterRestart_IsRefused()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        system.Profiles.AddReady(identity.LogicalDeviceName);
        var server = new SimulatedMeterServer(identity, MeterState.CreateNew(identity.Serial, 1000, TimeProvider.System), new MeterSecurity(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), TimeProvider.System);
        byte[] captured = server.ConnectivityPushMessages().Single();

        using var genuine = new TcpClient();
        await genuine.ConnectAsync(IPAddress.Loopback, system.Port, stop.Token);
        await genuine.GetStream().WriteAsync(captured, stop.Token);
        int answered = await ReadOrClosedAsync(genuine);
        uint? accepted = system.Profiles.HighestPushCounter(identity.LogicalDeviceName);

        await system.RestartConnectorAsync();
        using var replay = new TcpClient();
        await replay.ConnectAsync(IPAddress.Loopback, system.Port, stop.Token);
        await replay.GetStream().WriteAsync(captured, stop.Token);
        int replayed = await ReadOrClosedAsync(replay);

        Assert.True(answered > 0, "The genuine push was not answered with an association request.");
        Assert.NotNull(accepted);
        Assert.Equal(0, replayed);
        Assert.Equal(accepted, system.Profiles.HighestPushCounter(identity.LogicalDeviceName));
    }

    /// <summary>The bytes the Connector sent on an accepted connection (its AARQ), or 0 once it closed a refused one.</summary>
    private async Task<int> ReadOrClosedAsync(TcpClient client)
    {
        try
        {
            return await client.GetStream().ReadAsync(new byte[256], stop.Token).AsTask().WaitAsync(TimeSpan.FromSeconds(10), stop.Token);
        }
        catch (IOException)
        {
            return 0;
        }
    }
}
