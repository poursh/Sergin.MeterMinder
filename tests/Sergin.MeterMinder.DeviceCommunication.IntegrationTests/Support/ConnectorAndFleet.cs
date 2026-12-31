using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceSimulator;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>
/// A Connector and one or more simulator fleets in this process, on a free loopback port. The listener reads its meter
/// profiles from an <see cref="InMemoryDeviceDirectory"/> and its COSEM requests from an <see cref="InMemoryCosemRequestQueue"/>,
/// both outliving a Connector restart, so no database is needed.
/// </summary>
internal sealed class ConnectorAndFleet : IAsyncDisposable
{
    private readonly Dictionary<string, string?> connectorSettings;
    private readonly Action<IServiceCollection>? configure;
    private readonly List<IHost> fleets = [];
    private readonly List<Dictionary<string, string?>> fleetSettings = [];
    private uint gateways;
    private uint goldcardGateways;
    private readonly string stateDirectory = Directory.CreateTempSubdirectory("connector-").FullName;
    private IHost connector;

    private ConnectorAndFleet(
        Dictionary<string, string?> connectorSettings,
        IHost connector,
        InMemoryDeviceDirectory directory,
        InMemoryCosemRequestQueue requests,
        InMemoryObjectListStore objectLists,
        InMemoryDevicePresenceStore presence,
        Action<IServiceCollection>? configure)
    {
        this.connectorSettings = connectorSettings;
        this.configure = configure;
        this.connector = connector;
        Profiles = directory;
        Requests = requests;
        ObjectLists = objectLists;
        Presence = presence;
    }

    public int Port { get; private init; }

    /// <summary>The port of the second listener, the one Goldcard DCUs dial.</summary>
    public int GoldcardPort { get; private init; }

    public InMemoryDeviceDirectory Profiles { get; }

    public InMemoryCosemRequestQueue Requests { get; }

    public InMemoryObjectListStore ObjectLists { get; }

    public InMemoryDevicePresenceStore Presence { get; }

    public OnlineDevices OnlineDevices => connector.Services.GetRequiredService<OnlineDevices>();

    public GatewayInvokeIds InvokeIds => connector.Services.GetRequiredService<GatewayInvokeIds>();

    public MeterReader MeterReader => connector.Services.GetRequiredService<MeterReader>();

    public ICosemRequestSender Sender => connector.Services.GetRequiredService<ICosemRequestSender>();

    public MeterSessions MeterSessions => connector.Services.GetRequiredService<MeterSessions>();

    /// <summary>Starts a Connector; <paramref name="configure"/> registers services before the listener (a fake sender, say), on every restart too.</summary>
    public static async Task<ConnectorAndFleet> StartConnectorAsync(
        Dictionary<string, string?>? overrides = null, Action<IServiceCollection>? configure = null)
    {
        (int port, int goldcardPort) = FreePorts();
        var settings = new Dictionary<string, string?>
        {
            ["Sergin:Connector:Port"] = port.ToString(CultureInfo.InvariantCulture),
            ["Sergin:Connector:IdentificationTimeoutSeconds"] = "5",
            ["Sergin:Connector:ReceiveTimeoutSeconds"] = "5",
            ["Sergin:Connector:Goldcard:Enabled"] = "true",
            ["Sergin:Connector:Goldcard:Port"] = goldcardPort.ToString(CultureInfo.InvariantCulture),
        };
        foreach ((string key, string? value) in overrides ?? [])
        {
            settings[key] = value;
        }

        var directory = new InMemoryDeviceDirectory();
        var requests = new InMemoryCosemRequestQueue(directory);
        var objectLists = new InMemoryObjectListStore();
        var presence = new InMemoryDevicePresenceStore();
        IHost connector = BuildConnector(settings, directory, requests, objectLists, presence, configure);
        await connector.StartAsync();

        return new ConnectorAndFleet(settings, connector, directory, requests, objectLists, presence, configure) { Port = port, GoldcardPort = goldcardPort };
    }

    /// <summary>The logical device name the simulator gives the meter with <paramref name="serial"/>.</summary>
    public static string NameOf(uint serial)
    {
        var meters = new SimulatorMeterOptions();
        return new MeterIdentity(meters.Manufacturer, meters.ManufacturerNumber, meters.Type, meters.FunctionType, meters.ProductionYear, serial).LogicalDeviceName;
    }

    /// <summary>The logical device name the simulator gives the gateway with <paramref name="serial"/>.</summary>
    public static string GatewayNameOf(uint serial)
    {
        var meters = new SimulatorMeterOptions();
        return new MeterIdentity(meters.Manufacturer, meters.ManufacturerNumber, MeterType.Gateway, meters.FunctionType, meters.ProductionYear, serial).LogicalDeviceName;
    }

    /// <summary>
    /// Starts one gateway with <paramref name="meters"/> meters behind it and no direct meter, each with its profile: the first
    /// gateway has serial 1 and meters from 10 001 001, the next one serial 2 and meters from 10 001 101. <paramref name="simulator"/>
    /// sets more <c>Simulator:</c> keys (<c>Gateways:PushMetersFirst</c>, say). The meters count as just read, so that the Connector
    /// does not read them by itself, unless <paramref name="metersRead"/> is false: then they are as the directory has them.
    /// </summary>
    public async Task AddGatewayAsync(int meters, Dictionary<string, string?>? simulator = null, int maxParallel = 1, bool metersReady = true, bool metersRead = true)
    {
        uint firstMeter = 10_001_001 + gateways * 100;
        uint serial = ++gateways;
        string name = GatewayNameOf(serial);
        Profiles.AddGateway(name, maxParallel);
        for (uint meter = firstMeter; meter < firstMeter + (uint)meters; meter++)
        {
            Profiles.AddBehindGateway(NameOf(meter), name, SimulatedGateway.AddressOf(meter), metersReady);
            if (metersRead)
            {
                Profiles.SetLastRead(NameOf(meter), TimeSpan.Zero);
            }
        }

        var settings = new Dictionary<string, string?>
        {
            ["Gateways:Count"] = "1",
            ["Gateways:FirstSerial"] = serial.ToString(CultureInfo.InvariantCulture),
            ["Gateways:MetersPerGateway"] = meters.ToString(CultureInfo.InvariantCulture),
            ["Gateways:FirstMeterSerial"] = firstMeter.ToString(CultureInfo.InvariantCulture),
        };
        foreach ((string key, string? value) in simulator ?? [])
        {
            settings[key] = value;
        }

        await AddFleetAsync(0, stateName: $"gateway-{serial}", registerReady: false, simulator: settings);
    }

    /// <summary>The number, and so the logical device name, of the first Goldcard DCU <see cref="AddGoldcardAsync"/> starts.</summary>
    public const string FirstGoldcard = "GCED90000005";

    /// <summary>The number, and so the logical device name, of the first meter behind the first Goldcard DCU.</summary>
    public const string FirstGoldcardMeter = "175800006421";

    /// <summary>
    /// Starts one Goldcard DCU with <paramref name="meters"/> meters behind it and no direct meter, each with its profile: the
    /// first DCU is <see cref="FirstGoldcard"/> with meters from <see cref="FirstGoldcardMeter"/>, the next one has the next number
    /// and meters 100 further. The meters count as just read. <paramref name="password"/> is the profile's; the DCU takes
    /// 12345678 unless <paramref name="simulator"/> (<c>GoldcardGateways:Password</c>) says otherwise.
    /// </summary>
    public async Task AddGoldcardAsync(int meters, Dictionary<string, string?>? simulator = null, string password = "12345678")
    {
        uint number = 90_000_005 + goldcardGateways;
        long firstMeter = 175_800_006_421 + goldcardGateways * 100;
        goldcardGateways++;
        string name = $"GCED{number}";
        Profiles.AddGoldcardGateway(name, password);
        for (long meter = firstMeter; meter < firstMeter + meters; meter++)
        {
            string meterName = meter.ToString(CultureInfo.InvariantCulture);
            Profiles.AddBehindGoldcard(meterName, name, Encoding.ASCII.GetBytes(meterName));
            Profiles.SetLastRead(meterName, TimeSpan.Zero);
        }

        var settings = new Dictionary<string, string?>
        {
            ["GoldcardGateways:Count"] = "1",
            ["GoldcardGateways:ConnectorPort"] = GoldcardPort.ToString(CultureInfo.InvariantCulture),
            ["GoldcardGateways:FirstNumber"] = number.ToString(CultureInfo.InvariantCulture),
            ["GoldcardGateways:MetersPerGateway"] = meters.ToString(CultureInfo.InvariantCulture),
            ["GoldcardGateways:FirstMeterNumber"] = firstMeter.ToString(CultureInfo.InvariantCulture),
        };
        foreach ((string key, string? value) in simulator ?? [])
        {
            settings[key] = value;
        }

        await AddFleetAsync(0, stateName: $"goldcard-{number}", registerReady: false, simulator: settings);
    }

    /// <summary>Starts a fleet; unless <paramref name="registerReady"/> is false, each of its meters first gets a Ready profile with the test keys. <paramref name="simulator"/> sets more <c>Simulator:</c> keys (the firmware version, say); <paramref name="maxPduSize"/> is the PDU size the profiles ask for.</summary>
    public async Task AddFleetAsync(int count, uint firstSerial = 10_000_001, string authenticationKeyHex = TestKeys.AuthenticationKeyHex, string stateName = "state", bool registerReady = true, Dictionary<string, string?>? simulator = null, ushort maxPduSize = 1024)
    {
        if (registerReady)
        {
            for (uint serial = firstSerial; serial < firstSerial + (uint)count; serial++)
            {
                Profiles.AddReady(NameOf(serial), maxPduSize: maxPduSize);
            }
        }

        var settings = new Dictionary<string, string?>
        {
            ["Simulator:ConnectorHost"] = "127.0.0.1",
            ["Simulator:ConnectorPort"] = Port.ToString(CultureInfo.InvariantCulture),
            ["Simulator:StartupSpreadSeconds"] = "0",
            ["Simulator:RedialDelaySeconds"] = "1",
            ["Simulator:StateFile"] = Path.Combine(stateDirectory, stateName + ".json"),
            ["Simulator:Security:AuthenticationKey"] = authenticationKeyHex,
            ["Simulator:Security:EncryptionKey"] = TestKeys.EncryptionKeyHex,
            ["Simulator:Security:MasterKey"] = TestKeys.MasterKeyHex,
            ["Simulator:Meters:Count"] = count.ToString(CultureInfo.InvariantCulture),
            ["Simulator:Meters:FirstSerial"] = firstSerial.ToString(CultureInfo.InvariantCulture),
        };

        foreach ((string key, string? value) in simulator ?? [])
        {
            settings["Simulator:" + key] = value;
        }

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
    public async Task WaitForAsync(Func<OnlineDevices, bool> condition, TimeSpan timeout)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow + timeout;
        while (!condition(OnlineDevices))
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail($"Condition not met within {timeout}: {OnlineDevices.LastReadings.Count} read, {OnlineDevices.Failures.Count} failed, {OnlineDevices.OnlineCount} online.");
            }

            await Task.Delay(100);
        }
    }

    /// <summary>Stops the Connector for good; dispose still works.</summary>
    public Task StopConnectorAsync() => connector.StopAsync();

    public async Task RestartConnectorAsync()
    {
        await connector.StopAsync();
        connector.Dispose();
        connector = BuildConnector(connectorSettings, Profiles, Requests, ObjectLists, Presence, configure);
        await connector.StartAsync();
    }

    /// <summary>The associations the meters behind the gateways of one fleet held.</summary>
    public GatewayAssociations AssociationsOf(int fleet) => fleets[fleet].Services.GetRequiredService<GatewayAssociations>();

    /// <summary>What happened at the Goldcard DCUs of one fleet.</summary>
    public GoldcardRecord GoldcardOf(int fleet) => fleets[fleet].Services.GetRequiredService<GoldcardRecord>();

    /// <summary>Stops one fleet, so its meters hang up while the others stay connected.</summary>
    public Task StopFleetAsync(int index) => fleets[index].StopAsync();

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

    private static IHost BuildConnector(
        Dictionary<string, string?> settings,
        InMemoryDeviceDirectory directory,
        InMemoryCosemRequestQueue requests,
        InMemoryObjectListStore objectLists,
        InMemoryDevicePresenceStore presence,
        Action<IServiceCollection>? configure)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddSingleton<IDeviceDirectory>(directory);
        builder.Services.AddSingleton<ICosemRequestQueue>(requests);
        builder.Services.AddSingleton<IObjectListStore>(objectLists);
        builder.Services.AddSingleton<IDevicePresenceStore>(presence);
        builder.Services.AddTestCosemSecrets();
        configure?.Invoke(builder.Services);
        builder.AddConnectorListener(listeners => listeners.AddGoldcard());
        return builder.Build();
    }

    // Both held at once, so that they differ.
    private static (int First, int Second) FreePorts()
    {
        using var first = new TcpListener(IPAddress.Loopback, 0);
        using var second = new TcpListener(IPAddress.Loopback, 0);
        first.Start();
        second.Start();
        return (((IPEndPoint)first.LocalEndpoint).Port, ((IPEndPoint)second.LocalEndpoint).Port);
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
        Requests.Dispose();
        Directory.Delete(stateDirectory, recursive: true);
    }
}
