using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging.Abstractions;
using Sergin.Dlms.Connections;
using Sergin.Dlms.Protocols.Wrapper;
using Sergin.Dlms.Server.Connections;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;
using Sergin.SharedKernel.Infrastructure.Times;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Connector;

public sealed class FirstContactReaderTests : IDisposable
{
    private static readonly MeterIdentity identity = new("SRG", 90, MeterType.SinglePhase, 7, 2026, 10000001);

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(20));

    public FirstContactReaderTests() => listener.Start();

    public void Dispose()
    {
        stop.Cancel();
        listener.Dispose();
        stop.Dispose();
    }

    // The reader works on the connection it is handed, never one looked up by name: a meter that redials during
    // its own first read would otherwise get two associations interleaved, or a replayed push would be read.
    [Fact]
    public async Task Reader_ReadsOverTheConnectionItWasHanded()
    {
        var state = MeterState.CreateNew(identity.Serial, 1000, TimeProvider.System);
        state.InstallationPushSent = true;
        var meter = new SimulatedMeter(identity, state, new MeterSecurity(TestKeys.AuthenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), TimeProvider.System, NullLogger.Instance);
        Task running = meter.RunAsync("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, stop.Token);
        TcpClient accepted = await listener.AcceptTcpClientAsync(stop.Token);
        using var client = new ClientConnection(accepted, new ConnectionOptions { IsUnsolicitedFrame = ConnectorFrames.IsPush });
        await client.WaitForFrameAsync(TimeSpan.FromSeconds(5), stop.Token);
        using var connection = new DeviceConnection(identity.LogicalDeviceName, client);
        var directory = new InMemoryDeviceDirectory();
        Guid profileId = directory.AddReady(identity.LogicalDeviceName);
        var identified = new IdentifiedDevices();
        identified.Remember((await directory.FindReadyAsync(identity.SystemTitle, stop.Token))!);
        using var online = new OnlineDevices(NullLogger<OnlineDevices>.Instance);
        var reader = new FirstContactReader(new ConnectorDeviceConfigurationProvider(identified), identified, directory, online, new MeterSessions(), new DefaultDateTimeProvider(), NullLogger<FirstContactReader>.Instance);

        await reader.OnConnectedAsync(connection, stop.Token);

        Assert.Empty(online.Failures);
        Assert.Equal(identity.SerialNumber, Assert.Single(online.LastReadings).SerialNumber);
        Assert.Equal(profileId, Assert.Single(directory.Reads).ProfileId);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    [Fact]
    public void ConnectorFrames_APushGoesToThePreEstablishedClient()
    {
        Assert.True(ConnectorFrames.IsPush(WrapperFrame.Build(1, 102, [0x0F])));
        Assert.False(ConnectorFrames.IsPush(WrapperFrame.Build(1, 1, [0xC4])));
        Assert.False(ConnectorFrames.IsPush([0x00, 0x01]));
    }
}
