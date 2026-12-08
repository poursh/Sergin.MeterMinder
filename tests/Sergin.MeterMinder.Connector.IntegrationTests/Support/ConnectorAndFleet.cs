using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sergin.MeterMinder.DeviceSimulator;
using Sergin.MeterMinder.Hosts.Connector;
using Sergin.MeterMinder.Hosts.Connector.Reading;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Support;

/// <summary>A Connector and one or more simulator fleets in this process, on a free loopback port.</summary>
internal sealed class ConnectorAndFleet : IAsyncDisposable
{
    private readonly Dictionary<string, string?> connectorSettings;
    private readonly List<IHost> fleets = [];
    private readonly List<Dictionary<string, string?>> fleetSettings = [];
    private readonly string directory = Directory.CreateTempSubdirectory("connector-").FullName;
    private IHost connector;

    private ConnectorAndFleet(Dictionary<string, string?> connectorSettings, IHost connector)
    {
        this.connectorSettings = connectorSettings;
        this.connector = connector;
    }

    public int Port { get; private init; }

    public OnlineMeters OnlineMeters => connector.Services.GetRequiredService<OnlineMeters>();

    public static async Task<ConnectorAndFleet> StartConnectorAsync(Dictionary<string, string?>? overrides = null)
    {
        int port = FreePort();
        var settings = new Dictionary<string, string?>
        {
            ["Sergin:Connector:Port"] = port.ToString(CultureInfo.InvariantCulture),
            ["Sergin:Connector:IdentificationTimeoutSeconds"] = "5",
            ["Sergin:Connector:ReceiveTimeoutSeconds"] = "5",
            ["Sergin:Connector:ClientSystemTitle"] = TestKeys.HesSystemTitle,
            ["Sergin:Connector:AuthenticationKey"] = TestKeys.AuthenticationKeyHex,
            ["Sergin:Connector:EncryptionKey"] = TestKeys.EncryptionKeyHex,
        };
        foreach ((string key, string? value) in overrides ?? [])
        {
            settings[key] = value;
        }

        IHost connector = BuildConnector(settings);
        await connector.StartAsync();

        return new ConnectorAndFleet(settings, connector) { Port = port };
    }

    public async Task AddFleetAsync(int count, uint firstSerial = 10_000_001, string authenticationKeyHex = TestKeys.AuthenticationKeyHex, string stateName = "state")
    {
        var settings = new Dictionary<string, string?>
        {
            ["Simulator:ConnectorHost"] = "127.0.0.1",
            ["Simulator:ConnectorPort"] = Port.ToString(CultureInfo.InvariantCulture),
            ["Simulator:StartupSpreadSeconds"] = "0",
            ["Simulator:RedialDelaySeconds"] = "1",
            ["Simulator:StateFile"] = Path.Combine(directory, stateName + ".json"),
            ["Simulator:Security:AuthenticationKey"] = authenticationKeyHex,
            ["Simulator:Security:EncryptionKey"] = TestKeys.EncryptionKeyHex,
            ["Simulator:Security:MasterKey"] = TestKeys.MasterKeyHex,
            ["Simulator:Meters:Count"] = count.ToString(CultureInfo.InvariantCulture),
            ["Simulator:Meters:FirstSerial"] = firstSerial.ToString(CultureInfo.InvariantCulture),
        };

        IHost fleet = BuildFleet(settings);
        await fleet.StartAsync();
        fleets.Add(fleet);
        fleetSettings.Add(settings);
    }

    private static IHost BuildFleet(Dictionary<string, string?> settings)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddDeviceSimulator(builder.Configuration.GetSection("Simulator"));
        return builder.Build();
    }

    /// <summary>Polls until <paramref name="condition"/> holds; fails the test when it never does.</summary>
    public async Task WaitForAsync(Func<OnlineMeters, bool> condition, TimeSpan timeout)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow + timeout;
        while (!condition(OnlineMeters))
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail($"Condition not met within {timeout}: {OnlineMeters.LastReadings.Count} read, {OnlineMeters.Failures.Count} failed, {OnlineMeters.OnlineCount} online.");
            }

            await Task.Delay(100);
        }
    }

    public async Task RestartConnectorAsync()
    {
        await connector.StopAsync();
        connector.Dispose();
        connector = BuildConnector(connectorSettings);
        await connector.StartAsync();
    }

    public async Task StopFleetsAsync()
    {
        foreach (IHost fleet in fleets)
        {
            await fleet.StopAsync();
        }
    }

    /// <summary>Stops every fleet (saving its state) and starts a new one from the same settings and state file.</summary>
    public async Task RestartFleetsAsync()
    {
        for (int i = 0; i < fleets.Count; i++)
        {
            await fleets[i].StopAsync();
            fleets[i].Dispose();
            fleets[i] = BuildFleet(fleetSettings[i]);
            await fleets[i].StartAsync();
        }
    }

    private static IHost BuildConnector(Dictionary<string, string?> settings)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddSerginConnector();
        return builder.Build();
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (IHost fleet in fleets)
        {
            await fleet.StopAsync();
            fleet.Dispose();
        }

        await connector.StopAsync();
        connector.Dispose();
        Directory.Delete(directory, recursive: true);
    }
}
