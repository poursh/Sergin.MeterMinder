using Microsoft.Extensions.Configuration;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceSimulator;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Simulator;

/// <summary>
/// The Development settings of the Connector and the simulator describe one fleet: the Connector seeds all of it, and the
/// simulator plays it without the devices that are offline on purpose.
/// </summary>
public sealed class DevelopmentSettingsTests
{
    private const int OfflineMeters = 20;
    private const int OfflineGateways = 1;
    private const int OfflineGoldcardGateways = 4;

    private readonly ConnectorDevSeedOptions seed = Read<ConnectorDevSeedOptions>(
        ConnectorDevSeedOptions.SectionName, "src/Hosts/Sergin.MeterMinder.Hosts.DeviceCommunication.Connector/appsettings.Development.json");

    private readonly SimulatorOptions simulator = Read<SimulatorOptions>(
        SimulatorOptions.SectionName,
        "tools/Sergin.MeterMinder.DeviceSimulator/appsettings.json",
        "tools/Sergin.MeterMinder.DeviceSimulator/appsettings.Development.json");

    [Fact]
    public void Connector_seeds_the_whole_fleet()
    {
        Assert.Equal((200, 10_000_001u), (seed.Count, seed.FirstSerial));
        Assert.Equal(
            (4, 1u, 40, 10_001_001u),
            (seed.Gateways.Count, seed.Gateways.FirstSerial, seed.Gateways.MetersPerGateway, seed.Gateways.FirstMeterSerial));
        Assert.Equal(
            (16, 90_000_005u, 40, 175_800_006_421L),
            (seed.Goldcard.Count, seed.Goldcard.FirstNumber, seed.Goldcard.MetersPerGateway, seed.Goldcard.FirstMeterNumber));
        Assert.NotNull(seed.ModelNames);
        Assert.Equal(
            ["E350", "HXE-DCU-50", "HXE110", "ITF-1P-100", "ITF-1P-150", "ITF-DCU-50", "OMNIPOWER 1P"],
            seed.ModelNames.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Simulator_plays_the_same_ranges_without_the_offline_devices()
    {
        Assert.Equal((seed.Count - OfflineMeters, seed.FirstSerial), (simulator.Meters.Count, simulator.Meters.FirstSerial));
        Assert.Equal(
            (seed.Gateways.Count - OfflineGateways, seed.Gateways.FirstSerial, seed.Gateways.MetersPerGateway, seed.Gateways.FirstMeterSerial),
            (simulator.Gateways.Count, simulator.Gateways.FirstSerial, simulator.Gateways.MetersPerGateway, simulator.Gateways.FirstMeterSerial));
        SimulatorGoldcardOptions goldcard = simulator.GoldcardGateways;
        Assert.Equal(
            (seed.Goldcard.Count - OfflineGoldcardGateways, seed.Goldcard.FirstNumber, seed.Goldcard.MetersPerGateway, seed.Goldcard.FirstMeterNumber, seed.Goldcard.Password),
            (goldcard.Count, goldcard.FirstNumber, goldcard.MetersPerGateway, goldcard.FirstMeterNumber, goldcard.Password));
    }

    [Fact]
    public void Simulator_plays_the_planned_faults()
    {
        Assert.Equal(
            (10d, 10d, 10d),
            (
                Math.Round(simulator.Meters.Count * simulator.MismatchShare),
                Math.Round(simulator.Meters.Count * simulator.ObjectListMismatchShare),
                Math.Round(simulator.Meters.Count * simulator.DemandingShare)));
        Assert.Equal((2, 2), (simulator.Gateways.SilentMeters, simulator.GoldcardGateways.SilentMeters));
    }

    // The demanding meters are the first after the mismatching ones; they take local time only.
    [Fact]
    public void Connector_seeds_a_time_zone_for_the_demanding_meters()
    {
        int mismatching = (int)Math.Round(simulator.Meters.Count * simulator.MismatchShare);

        Assert.Equal(
            ((int)Math.Round(simulator.Meters.Count * simulator.DemandingShare), simulator.Meters.FirstSerial + (uint)mismatching, "Asia/Tehran"),
            (seed.LocalTime.Count, seed.LocalTime.FirstSerial, seed.LocalTime.TimeZone));
    }

    // The fleet is set in the two files above only.
    [Fact]
    public void Compose_does_not_override_the_fleet()
        => Assert.DoesNotMatch(
            "Simulator__(Meters|Gateways|GoldcardGateways|MismatchShare|ObjectListMismatchShare|DemandingShare)",
            File.ReadAllText(PathOf("docker-compose/docker-compose.yml")));

    private static T Read<T>(string section, params string[] files)
        where T : class
    {
        var builder = new ConfigurationBuilder();
        foreach (string file in files)
        {
            builder.AddJsonFile(PathOf(file), optional: false);
        }

        T? options = builder.Build().GetSection(section).Get<T>();
        Assert.NotNull(options);

        return options;
    }

    private static string PathOf(string file)
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "Sergin.MeterMinder.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        Assert.NotNull(directory);

        return Path.Combine(directory, file);
    }
}
