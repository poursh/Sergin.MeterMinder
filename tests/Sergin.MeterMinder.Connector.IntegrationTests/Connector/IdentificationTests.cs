using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.Dlms;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Server.Connections;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;
using Sergin.MeterMinder.Hosts.Connector;
using Sergin.MeterMinder.Hosts.Connector.Identification;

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

    private static ConnectorOptions Options(double identificationTimeoutSeconds = 5) => new()
    {
        ClientSystemTitle = TestKeys.HesSystemTitle,
        AuthenticationKey = TestKeys.AuthenticationKeyHex,
        EncryptionKey = TestKeys.EncryptionKeyHex,
        IdentificationTimeoutSeconds = identificationTimeoutSeconds,
    };

    private static ConnectivityPushIdentifierProvider Provider(ConnectorOptions options, PushCounters? counters = null)
        => new(Microsoft.Extensions.Options.Options.Create(options), counters ?? new PushCounters(), NullLogger<ConnectivityPushIdentifierProvider>.Instance);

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
        var counters = new PushCounters();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        using var genuine = new TcpClient();
        await genuine.ConnectAsync(IPAddress.Loopback, port, stop.Token);
        ClientConnection first = await AcceptAsync();
        await genuine.GetStream().WriteAsync(captured, stop.Token);
        Result<string> accepted = await Provider(Options(), counters).GetDeviceIdentifier(first);

        using var replay = new TcpClient();
        await replay.ConnectAsync(IPAddress.Loopback, port, stop.Token);
        ClientConnection second = await AcceptAsync();
        await replay.GetStream().WriteAsync(captured, stop.Token);
        Result<string> replayed = await Provider(Options(), counters).GetDeviceIdentifier(second);

        Assert.True(accepted.IsSuccessfull, accepted.ErrorReason?.ErrorMessage);
        Assert.False(replayed.IsSuccessfull);
    }

    [Fact]
    public async Task ConfigurationProvider_BuildsWrapperHlsGmacConfiguration()
    {
        var provider = new ConnectorDeviceConfigurationProvider(Microsoft.Extensions.Options.Options.Create(Options()));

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
}
