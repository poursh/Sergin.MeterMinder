using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Simulator;

public sealed class SimulatorFleetTests : IDisposable
{
    private readonly TcpListener connector = new(IPAddress.Loopback, 0);
    private readonly string stateFile = Path.Combine(Directory.CreateTempSubdirectory("fleet-").FullName, "state.json");
    private readonly List<TcpClient> accepted = [];

    public SimulatorFleetTests() => connector.Start();

    public void Dispose()
    {
        accepted.ForEach(client => client.Dispose());
        connector.Dispose();
        Directory.Delete(Path.GetDirectoryName(stateFile)!, recursive: true);
    }

    private IHost BuildFleet(int count, Dictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Simulator:ConnectorHost"] = "127.0.0.1",
            ["Simulator:ConnectorPort"] = ((IPEndPoint)connector.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Simulator:StartupSpreadSeconds"] = "0",
            ["Simulator:RedialDelaySeconds"] = "1",
            ["Simulator:StateFile"] = stateFile,
            ["Simulator:Security:AuthenticationKey"] = TestKeys.AuthenticationKeyHex,
            ["Simulator:Security:EncryptionKey"] = TestKeys.EncryptionKeyHex,
            ["Simulator:Security:MasterKey"] = TestKeys.MasterKeyHex,
            ["Simulator:Meters:Count"] = count.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        foreach ((string key, string? value) in overrides ?? [])
        {
            settings[key] = value;
        }

        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddDeviceSimulator(builder.Configuration.GetSection("Simulator"));
        return builder.Build();
    }

    private async Task AcceptAsync(int count, TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout);
        for (int i = 0; i < count; i++)
        {
            accepted.Add(await connector.AcceptTcpClientAsync(cancel.Token));
        }
    }

    [Fact]
    public async Task Fleet_ConnectsEveryMeter()
    {
        using IHost fleet = BuildFleet(3);
        await fleet.StartAsync();

        await AcceptAsync(3, TimeSpan.FromSeconds(5));

        Assert.Equal(3, accepted.Count);
        await fleet.StopAsync();
    }

    [Fact]
    public async Task Fleet_RedialsAfterTheServerDropsTheSocket()
    {
        using IHost fleet = BuildFleet(3);
        await fleet.StartAsync();
        await AcceptAsync(3, TimeSpan.FromSeconds(5));

        accepted[0].Dispose();

        await AcceptAsync(1, TimeSpan.FromSeconds(3));
        Assert.Equal(4, accepted.Count);
        await fleet.StopAsync();
    }

    [Fact]
    public async Task Fleet_SavesStateOnStop()
    {
        using IHost fleet = BuildFleet(3);
        await fleet.StartAsync();
        await AcceptAsync(3, TimeSpan.FromSeconds(5));

        await fleet.StopAsync();

        IReadOnlyDictionary<uint, MeterState> saved = new MeterStateStore(stateFile).Load();
        Assert.Equal(3, saved.Count);
        Assert.All(saved.Values, state => Assert.True(state.InstallationPushSent));
    }

    [Fact]
    public async Task Options_MissingKey_FailsStartNamingTheKey()
    {
        using IHost fleet = BuildFleet(1, new() { ["Simulator:Security:AuthenticationKey"] = "" });

        OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => fleet.StartAsync());

        Assert.Contains("Simulator:Security:AuthenticationKey", error.Message, StringComparison.Ordinal);
    }
}
