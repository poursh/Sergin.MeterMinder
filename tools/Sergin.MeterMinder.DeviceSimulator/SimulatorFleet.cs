using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceSimulator;

/// <summary>
/// Runs every configured meter and gateway: each dials in after its share of the startup spread, and redials whenever its
/// connection closes. Meter state is saved every 30 seconds and on stop, except that of the Goldcard gateways and their meters,
/// whose numbers are no serials.
/// </summary>
internal sealed partial class SimulatorFleet(
    IOptions<SimulatorOptions> options,
    MeterStateStore stateStore,
    TimeProvider time,
    GatewayAssociations associations,
    GoldcardRecord goldcardRecord,
    ILoggerFactory loggerFactory) : BackgroundService
{
    private static readonly TimeSpan saveInterval = TimeSpan.FromSeconds(30);

    private readonly ILogger logger = loggerFactory.CreateLogger<SimulatorFleet>();
    private readonly List<MeterState> states = [];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        SimulatorOptions settings = options.Value;
        IReadOnlyDictionary<uint, MeterState> saved = stateStore.Load();
        var security = settings.Security.ToMeterSecurity();

        var meters = new List<SimulatedMeter>();
        for (int i = 0; i < settings.Meters.Count; i++)
        {
            (MeterIdentity identity, MeterState state) = Device(settings, saved, settings.Meters.Type, settings.Meters.FirstSerial + (uint)i);
            meters.Add(new SimulatedMeter(identity, state, security, time, logger, FirmwareOf(settings, i), ObjectListDiffers(settings, i), IsDemanding(settings, i)));
        }

        List<SimulatedGateway> gateways = CreateGateways(settings, saved, security);
        List<SimulatedGoldcardGateway> goldcardGateways = CreateGoldcardGateways(settings);

        LogStarting(logger, meters.Count, settings.ConnectorHost, settings.ConnectorPort);
        if (gateways.Count > 0)
        {
            LogStartingGateways(logger, gateways.Count, settings.Gateways.MetersPerGateway);
        }

        if (goldcardGateways.Count > 0)
        {
            LogStartingGoldcardGateways(logger, goldcardGateways.Count, settings.GoldcardGateways.MetersPerGateway, settings.ConnectorHost, settings.GoldcardGateways.ConnectorPort);
        }

        Dialler[] diallers =
        [
            .. meters.Select(meter => new Dialler(meter.Identity.LogicalDeviceName, settings.ConnectorPort, meter.RunAsync)),
            .. gateways.Select(gateway => new Dialler(gateway.Identity.LogicalDeviceName, settings.ConnectorPort, gateway.RunAsync)),
            .. goldcardGateways.Select(gateway => new Dialler(gateway.Number, settings.GoldcardGateways.ConnectorPort, gateway.RunAsync)),
        ];
        TimeSpan step = diallers.Length > 1 ? TimeSpan.FromSeconds(settings.StartupSpreadSeconds / diallers.Length) : TimeSpan.Zero;
        Task[] running = [.. diallers.Select((dialler, index) => RunDeviceAsync(dialler, step * index, settings, stoppingToken)), SaveRegularlyAsync(stoppingToken)];

        await Task.WhenAll(running);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        Save();
    }

    private List<SimulatedGateway> CreateGateways(SimulatorOptions settings, IReadOnlyDictionary<uint, MeterState> saved, MeterSecurity security)
    {
        string? firmwareVersion = string.IsNullOrEmpty(settings.FirmwareVersion) ? null : settings.FirmwareVersion;
        var gateways = new List<SimulatedGateway>();
        for (int i = 0; i < settings.Gateways.Count; i++)
        {
            uint firstMeter = settings.Gateways.FirstMeterSerial + (uint)(i * settings.Gateways.MetersPerGateway);
            (MeterIdentity Identity, MeterState State)[] behind =
                [.. Enumerable.Range(0, settings.Gateways.MetersPerGateway).Select(n => Device(settings, saved, settings.Meters.Type, firstMeter + (uint)n))];
            (MeterIdentity identity, MeterState state) = Device(settings, saved, MeterType.Gateway, settings.Gateways.FirstSerial + (uint)i);
            gateways.Add(new SimulatedGateway(identity, state, behind, security, time, logger, settings.Gateways, firmwareVersion, associations));
        }

        return gateways;
    }

    private List<SimulatedGoldcardGateway> CreateGoldcardGateways(SimulatorOptions settings)
    {
        SimulatorGoldcardOptions goldcard = settings.GoldcardGateways;
        string? firmwareVersion = string.IsNullOrEmpty(settings.FirmwareVersion) ? null : settings.FirmwareVersion;
        var gateways = new List<SimulatedGoldcardGateway>();
        for (int i = 0; i < goldcard.Count; i++)
        {
            long firstMeter = goldcard.FirstMeterNumber + (long)i * goldcard.MetersPerGateway;
            (string Number, MeterState State)[] behind =
            [
                .. Enumerable.Range(0, goldcard.MetersPerGateway).Select(n => (
                    (firstMeter + n).ToString(CultureInfo.InvariantCulture),
                    MeterState.CreateNew(unchecked((uint)(firstMeter + n)), settings.Meters.LoadWatts, time))),
            ];
            long number = (long)goldcard.FirstNumber + i;
            gateways.Add(new SimulatedGoldcardGateway(
                string.Create(CultureInfo.InvariantCulture, $"GCED{number:D8}"), MeterState.CreateNew(unchecked((uint)number), 0, time),
                behind, goldcard, goldcardRecord, time, logger, firmwareVersion));
        }

        return gateways;
    }

    /// <summary>A device's identity and its saved state, or a new one; the state is saved with the others from now on.</summary>
    private (MeterIdentity Identity, MeterState State) Device(SimulatorOptions settings, IReadOnlyDictionary<uint, MeterState> saved, MeterType type, uint serial)
    {
        double loadWatts = type == MeterType.Gateway ? 0 : settings.Meters.LoadWatts;
        MeterState state = saved.TryGetValue(serial, out MeterState? known) ? known : MeterState.CreateNew(serial, loadWatts, time);
        states.Add(state);

        return (new MeterIdentity(
            settings.Meters.Manufacturer, settings.Meters.ManufacturerNumber, type,
            settings.Meters.FunctionType, settings.Meters.ProductionYear, serial), state);
    }

    private async Task RunDeviceAsync(Dialler dialler, TimeSpan startDelay, SimulatorOptions settings, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(startDelay, time, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await dialler.RunAsync(settings.ConnectorHost, dialler.Port, stoppingToken);
                }
                catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException)
                {
                    LogDialFailed(logger, dialler.LogicalDeviceName, ex.Message);
                }

                await Task.Delay(RedialDelay(settings.RedialDelaySeconds), time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping.
        }
    }

    /// <summary>What dials in on its own socket, and the Connector's port it dials: a meter or a gateway.</summary>
    private sealed record Dialler(string LogicalDeviceName, int Port, Func<string, int, CancellationToken, Task> RunAsync);

    private async Task SaveRegularlyAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(saveInterval, time, stoppingToken);
                Save();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping; StopAsync saves once more.
        }
    }

    private void Save()
    {
        lock (states)
        {
            stateStore.Save(states);
        }
    }

    /// <summary>The firmware meter <paramref name="index"/> reports: null (none) when no version is set, else the mismatch version for the first <c>MismatchShare</c> of the meters.</summary>
    private static string? FirmwareOf(SimulatorOptions settings, int index)
    {
        if (string.IsNullOrEmpty(settings.FirmwareVersion))
        {
            return null;
        }

        return index < MetersIn(settings, settings.MismatchShare) ? settings.MismatchVersion : settings.FirmwareVersion;
    }

    /// <summary>Whether meter <paramref name="index"/> is one of the last <c>ObjectListMismatchShare</c> of the meters, which list their objects differently.</summary>
    private static bool ObjectListDiffers(SimulatorOptions settings, int index)
        => index >= settings.Meters.Count - MetersIn(settings, settings.ObjectListMismatchShare);

    /// <summary>Whether meter <paramref name="index"/> is in the <c>DemandingShare</c> of the meters, which starts after the <c>MismatchShare</c>.</summary>
    private static bool IsDemanding(SimulatorOptions settings, int index)
    {
        int first = MetersIn(settings, settings.MismatchShare);

        return index >= first && index < first + MetersIn(settings, settings.DemandingShare);
    }

    private static int MetersIn(SimulatorOptions settings, double share) => (int)Math.Round(settings.Meters.Count * share, MidpointRounding.AwayFromZero);

    private static TimeSpan RedialDelay(double seconds)
    {
#pragma warning disable CA5394 // jitter, not security
        double jitter = 0.5 + Random.Shared.NextDouble();
#pragma warning restore CA5394

        return TimeSpan.FromSeconds(seconds * jitter);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting {Count} simulated meters against {Host}:{Port}.")]
    private static partial void LogStarting(ILogger logger, int count, string host, int port);

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting {Count} simulated gateways with {MetersPerGateway} meters each.")]
    private static partial void LogStartingGateways(ILogger logger, int count, int metersPerGateway);

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting {Count} simulated Goldcard gateways with {MetersPerGateway} meters each against {Host}:{Port}.")]
    private static partial void LogStartingGoldcardGateways(ILogger logger, int count, int metersPerGateway, string host, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Meter {LogicalDeviceName} could not reach the Connector: {Reason}")]
    private static partial void LogDialFailed(ILogger logger, string logicalDeviceName, string reason);
}
