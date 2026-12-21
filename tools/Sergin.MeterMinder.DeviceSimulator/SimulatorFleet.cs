using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceSimulator;

/// <summary>
/// Runs every configured meter: each dials in after its share of the startup spread, and redials whenever its
/// connection closes. Meter state is saved every 30 seconds and on stop.
/// </summary>
internal sealed partial class SimulatorFleet(
    IOptions<SimulatorOptions> options,
    MeterStateStore stateStore,
    TimeProvider time,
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
            uint serial = settings.Meters.FirstSerial + (uint)i;
            MeterState state = saved.TryGetValue(serial, out MeterState? known)
                ? known
                : MeterState.CreateNew(serial, settings.Meters.LoadWatts, time);
            states.Add(state);

            var identity = new MeterIdentity(
                settings.Meters.Manufacturer, settings.Meters.ManufacturerNumber, settings.Meters.Type,
                settings.Meters.FunctionType, settings.Meters.ProductionYear, serial);
            meters.Add(new SimulatedMeter(identity, state, security, time, logger, FirmwareOf(settings, i), ObjectListDiffers(settings, i)));
        }

        LogStarting(logger, meters.Count, settings.ConnectorHost, settings.ConnectorPort);

        TimeSpan step = meters.Count > 1 ? TimeSpan.FromSeconds(settings.StartupSpreadSeconds / meters.Count) : TimeSpan.Zero;
        Task[] running = [.. meters.Select((meter, index) => RunMeterAsync(meter, step * index, settings, stoppingToken)), SaveRegularlyAsync(stoppingToken)];

        await Task.WhenAll(running);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        Save();
    }

    private async Task RunMeterAsync(SimulatedMeter meter, TimeSpan startDelay, SimulatorOptions settings, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(startDelay, time, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await meter.RunAsync(settings.ConnectorHost, settings.ConnectorPort, stoppingToken);
                }
                catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException)
                {
                    LogDialFailed(logger, meter.Identity.LogicalDeviceName, ex.Message);
                }

                await Task.Delay(RedialDelay(settings.RedialDelaySeconds), time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping.
        }
    }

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

        int mismatching = (int)Math.Round(settings.Meters.Count * settings.MismatchShare, MidpointRounding.AwayFromZero);

        return index < mismatching ? settings.MismatchVersion : settings.FirmwareVersion;
    }

    /// <summary>Whether meter <paramref name="index"/> is one of the last <c>ObjectListMismatchShare</c> of the meters, which list their objects differently.</summary>
    private static bool ObjectListDiffers(SimulatorOptions settings, int index)
    {
        int differing = (int)Math.Round(settings.Meters.Count * settings.ObjectListMismatchShare, MidpointRounding.AwayFromZero);

        return index >= settings.Meters.Count - differing;
    }

    private static TimeSpan RedialDelay(double seconds)
    {
#pragma warning disable CA5394 // jitter, not security
        double jitter = 0.5 + Random.Shared.NextDouble();
#pragma warning restore CA5394

        return TimeSpan.FromSeconds(seconds * jitter);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting {Count} simulated meters against {Host}:{Port}.")]
    private static partial void LogStarting(ILogger logger, int count, string host, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Meter {LogicalDeviceName} could not reach the Connector: {Reason}")]
    private static partial void LogDialFailed(ILogger logger, string logicalDeviceName, string reason);
}
