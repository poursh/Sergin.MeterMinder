using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Simulator;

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

    private static string PortOf(TcpListener listener)
        => ((IPEndPoint)listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private IHost BuildFleet(int count, Dictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Simulator:ConnectorHost"] = "127.0.0.1",
            ["Simulator:ConnectorPort"] = PortOf(connector),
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

    [Theory]
    [InlineData("Count", "-1")]
    [InlineData("MetersPerGateway", "-1")]
    [InlineData("SilentMeters", "-1")]
    [InlineData("ResponseDelayMilliseconds", "-1")]
    [InlineData("FirstMeterNumber", "-1")]
    [InlineData("ConnectorPort", "0")]
    [InlineData("ConnectorPort", "65536")]
    [InlineData("Password", "")]
    [InlineData("Password", "123456789012345678901234567890123")]
    [InlineData("Password", "tab\there")]
    [InlineData("HeartbeatSeconds", "0")]
    public async Task Bad_goldcard_settings_fail_start_naming_the_key(string key, string value)
    {
        using IHost fleet = BuildFleet(1, new() { ["Simulator:GoldcardGateways:Count"] = "1", [$"Simulator:GoldcardGateways:{key}"] = value });

        OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => fleet.StartAsync());

        Assert.Contains($"Simulator:GoldcardGateways:{key} ", Assert.Single(error.Failures), StringComparison.Ordinal);
        if (key == "Password" && value.Length > 0)
        {
            Assert.DoesNotContain(value, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Meters_count_0_is_allowed_with_a_goldcard_gateway()
    {
        using IHost fleet = BuildFleet(0, new()
        {
            ["Simulator:GoldcardGateways:Count"] = "1",
            ["Simulator:GoldcardGateways:ConnectorPort"] = PortOf(connector),
        });
        await fleet.StartAsync();

        await AcceptAsync(1, TimeSpan.FromSeconds(5));

        await fleet.StopAsync();
        Assert.Empty(new MeterStateStore(stateFile).Load());
    }

    [Fact]
    public async Task Goldcard_gateways_dial_their_own_port_with_their_own_numbers()
    {
        using var goldcard = new TcpListener(IPAddress.Loopback, 0);
        goldcard.Start();
        using IHost fleet = BuildFleet(1, new()
        {
            ["Simulator:GoldcardGateways:Count"] = "2",
            ["Simulator:GoldcardGateways:ConnectorPort"] = PortOf(goldcard),
        });
        await fleet.StartAsync();
        await AcceptAsync(1, TimeSpan.FromSeconds(5));

        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var numbers = new List<string>();
        for (int i = 0; i < 2; i++)
        {
            using TcpClient client = await goldcard.AcceptTcpClientAsync(cancel.Token);
            byte[] login = new byte[28];
            await client.GetStream().ReadExactlyAsync(login, cancel.Token);
            numbers.Add(Encoding.ASCII.GetString(login, 11, 12));
        }

        Assert.Equal(["GCED90000005", "GCED90000006"], numbers.Order(StringComparer.Ordinal));
        Assert.False(connector.Pending());
        await fleet.StopAsync();
    }
}
