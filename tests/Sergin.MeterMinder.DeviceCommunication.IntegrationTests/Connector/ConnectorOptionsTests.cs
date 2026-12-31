using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Server;
using Sergin.Dlms.Server.Connections;
using Sergin.Dlms.Server.Hosting.DlmsService.DependencyInjection;
using Sergin.Dlms.Server.Interfaces;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

/// <summary>
/// The listener's options are its address, port and timeouts; the keys and the client system title are a profile's and its
/// connection profile's, so they are no longer configuration.
/// </summary>
public class ConnectorOptionsTests
{
    private static IHost Build(Dictionary<string, string?> settings, Action<ConnectorListenerBuilder>? listeners = null)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddSingleton<IDeviceDirectory>(new InMemoryDeviceDirectory());
        builder.Services.AddSingleton<ICosemRequestQueue, InMemoryCosemRequestQueue>();
        builder.Services.AddSingleton<IObjectListStore, InMemoryObjectListStore>();
        builder.Services.AddSingleton<IDevicePresenceStore, InMemoryDevicePresenceStore>();
        builder.Services.AddTestCosemSecrets();
        builder.AddConnectorListener(listeners);
        return builder.Build();
    }

    [Theory]
    [InlineData("ListenAddress", "localhost")]
    [InlineData("ListenAddress", "")]
    [InlineData("Port", "70000")]
    [InlineData("ReceiveTimeoutSeconds", "0")]
    [InlineData("IdentificationTimeoutSeconds", "0")]
    [InlineData("SchemaWaitSeconds", "-1")]
    [InlineData("GatewayMeterReadAgeHours", "0")]
    [InlineData("GatewayMeterReadAgeHours", "8761")]
    [InlineData("GatewayMeterReadAgeHours", "NaN")]
    [InlineData("GatewayMeterCheckMinutes", "0")]
    [InlineData("GatewayMeterCheckMinutes", "1441")]
    [InlineData("GatewayMeterCheckMinutes", "NaN")]
    public async Task Options_BadValue_FailsStartNamingTheKey(string key, string value)
    {
        using IHost host = Build(new() { ["Sergin:Connector:Port"] = "0", [$"Sergin:Connector:{key}"] = value });

        OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.Contains($"Sergin:Connector:{key}", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Options_NeedNoKeysOrTitle()
    {
        using IHost host = Build(new() { ["Sergin:Connector:Port"] = "0" });

        ConnectorListenerOptions options = host.Services.GetRequiredService<IOptions<ConnectorListenerOptions>>().Value;

        Assert.Equal(0, options.Port);
        Assert.Equal(10, options.IdentificationTimeoutSeconds);
        Assert.Equal(30, options.ReceiveTimeoutSeconds);
        Assert.Equal(24, options.GatewayMeterReadAgeHours);
        Assert.Equal(15, options.GatewayMeterCheckMinutes);
    }

    // This machine only by default, so a run outside a container opens no port to the network. The container image sets 0.0.0.0.
    [Theory]
    [InlineData(null, "127.0.0.1")]
    [InlineData("0.0.0.0", "0.0.0.0")]
    public void Listener_ListensOnTheConfiguredAddress_ElseOnLoopback(string? configured, string expected)
    {
        var settings = new Dictionary<string, string?> { ["Sergin:Connector:Port"] = "0" };
        if (configured is not null)
        {
            settings["Sergin:Connector:ListenAddress"] = configured;
        }

        using IHost host = Build(settings);

        SerginServer server = Assert.Single(host.Services.GetRequiredService<IOptions<SerginServersConfiguration>>().Value.Servers);
        Assert.Equal(expected, server.Configuration.ListenAddress.ToString());
    }

    [Fact]
    public void Added_listener_comes_after_the_meters_one()
    {
        var settings = new Dictionary<string, string?> { ["Sergin:Connector:Port"] = "0", ["Sergin:Connector:ReceiveTimeoutSeconds"] = "7" };
        int receiveTimeout = 0;

        using IHost alone = Build(settings);
        using IHost both = Build(settings, listeners =>
        {
            receiveTimeout = listeners.ReceiveTimeoutMilliseconds;
            listeners.AddListener<RefusingIdentifier>(new SerginDlmsServerConfiguration { Name = "extra" });
        });

        Assert.Equal(["meters"], NamesOf(alone));
        Assert.Equal(["meters", "extra"], NamesOf(both));
        Assert.Equal(7000, receiveTimeout);
        Assert.NotNull(both.Services.GetService<RefusingIdentifier>());

        static IEnumerable<string> NamesOf(IHost host)
            => host.Services.GetRequiredService<IOptions<SerginServersConfiguration>>().Value.Servers.Select(server => server.Configuration.Name);
    }

    [Fact]
    public void Goldcard_is_off_by_default()
    {
        using IHost host = Build(new() { ["Sergin:Connector:Port"] = "0" }, listeners => listeners.AddGoldcard());

        GoldcardListenerOptions goldcard = host.Services.GetRequiredService<IOptions<GoldcardListenerOptions>>().Value;

        Assert.Equal((false, "127.0.0.1", 4059), (goldcard.Enabled, goldcard.ListenAddress, goldcard.Port));
        Assert.Equal("meters", Assert.Single(host.Services.GetRequiredService<IOptions<SerginServersConfiguration>>().Value.Servers).Configuration.Name);
    }

    [Fact]
    public void Goldcard_when_on_listens_on_its_own_address_and_port()
    {
        using IHost host = Build(new()
        {
            ["Sergin:Connector:Port"] = "4056",
            ["Sergin:Connector:ReceiveTimeoutSeconds"] = "7",
            ["Sergin:Connector:Goldcard:Enabled"] = "true",
            ["Sergin:Connector:Goldcard:ListenAddress"] = "0.0.0.0",
        }, listeners => listeners.AddGoldcard());

        SerginServer[] servers = host.Services.GetRequiredService<IOptions<SerginServersConfiguration>>().Value.Servers;

        Assert.Equal(["meters", "goldcard"], servers.Select(server => server.Configuration.Name));
        Assert.Equal(("127.0.0.1", 4056, false), Listener(servers[0]));
        Assert.Equal(("0.0.0.0", 4059, true), Listener(servers[1]));
        Assert.Equal(7000, servers[1].Configuration.ReceiveTimeout);

        static (string Address, int Port, bool Skips) Listener(SerginServer server)
            => (server.Configuration.ListenAddress.ToString(), server.Configuration.Port, server.Configuration.SkipToNextFrame);
    }

    [Fact]
    public void Goldcard_enabled_but_not_added_opens_no_port()
    {
        using IHost host = Build(new() { ["Sergin:Connector:Port"] = "0", ["Sergin:Connector:Goldcard:Enabled"] = "true" });

        Assert.Equal("meters", Assert.Single(host.Services.GetRequiredService<IOptions<SerginServersConfiguration>>().Value.Servers).Configuration.Name);
    }

    [Theory]
    [InlineData("ListenAddress", "x")]
    [InlineData("Port", "-1")]
    [InlineData("Port", "65536")]
    [InlineData("Port", "4056")]
    public async Task Bad_goldcard_values_fail_start_naming_the_key(string key, string value)
    {
        using IHost host = Build(new()
        {
            ["Sergin:Connector:Port"] = "4056",
            ["Sergin:Connector:Goldcard:Enabled"] = "true",
            [$"Sergin:Connector:Goldcard:{key}"] = value,
        }, listeners => listeners.AddGoldcard());

        OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.Contains($"Sergin:Connector:Goldcard:{key}", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0", "0", true)]
    [InlineData("4056", "4056", false)]
    [InlineData("4056", "-1", false)]
    public void Equal_ports_are_allowed_when_one_is_0_or_goldcard_is_off(string port, string goldcardPort, bool enabled)
    {
        using IHost host = Build(new()
        {
            ["Sergin:Connector:Port"] = port,
            ["Sergin:Connector:Goldcard:Enabled"] = enabled.ToString(),
            ["Sergin:Connector:Goldcard:Port"] = goldcardPort,
        }, listeners => listeners.AddGoldcard());

        // Reading the options validates them.
        Assert.Equal(enabled, host.Services.GetRequiredService<IOptions<GoldcardListenerOptions>>().Value.Enabled);
    }

    // The seeded DCU is the one the simulator plays, so neither side needs settings to meet the other.
    [Fact]
    public void Goldcard_seed_defaults_equal_the_simulators()
    {
        var seed = new ConnectorDevSeedGoldcardOptions();
        var simulator = new SimulatorGoldcardOptions();

        Assert.Equal(
            (simulator.FirstNumber, simulator.MetersPerGateway, simulator.FirstMeterNumber, simulator.Password),
            (seed.FirstNumber, seed.MetersPerGateway, seed.FirstMeterNumber, seed.Password));
    }

    // The schema check and the Development seed read dc; a listener given its own directory (these tests) has no database.
    [Fact]
    public void Listener_WithItsOwnDirectory_RegistersNoDatabaseStartWork()
    {
        using IHost host = Build(new() { ["Sergin:Connector:Port"] = "0", ["Sergin:Connector:DevSeed:Count"] = "5" });

        IEnumerable<IHostedService> hosted = host.Services.GetServices<IHostedService>();

        Assert.DoesNotContain(hosted, service => service is ConnectorSchemaCheck or DeviceStandardsCheck or ConnectorDevSeeder);
    }

    private sealed class RefusingIdentifier : IDeviceIdentifierProvider
    {
        public Task<Result<string>> GetDeviceIdentifier(ClientConnection connection) => Task.FromResult(Result.Error<string>("refused"));
    }
}
