using System.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// Says which devices are connected to this Connector, for the pages to show: at start (which clears the rows a killed process of
/// the same name left), when a device connects (at once, but never sooner than <see cref="MinimumGap"/> after the renewal before,
/// as each renewal writes every row), and every <see cref="Renewal"/>, which also drops the ones that hung up. On
/// stop it clears its rows. A sign only: whatever the store does, it is logged and disturbs neither the listener nor the requests.
/// </summary>
internal sealed partial class DevicePresenceWriter(IDevicePresenceStore store, OnlineDevices online, ILogger<DevicePresenceWriter> logger)
    : BackgroundService
{
    internal static readonly TimeSpan Renewal = TimeSpan.FromSeconds(15);

    /// <summary>The least time between two renewals, so that many devices connecting at once share a few.</summary>
    internal static readonly TimeSpan MinimumGap = TimeSpan.FromSeconds(1);

    /// <summary>How long shutdown waits for the rows to be cleared; rows left behind stop counting by themselves.</summary>
    internal static readonly TimeSpan ClearLimit = TimeSpan.FromSeconds(3);

    // One renewal that hangs this long and the next one that works still fit in the 45 seconds a row counts.
    private static readonly TimeSpan renewLimit = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim connected = new(0, 1);

    public override void Dispose()
    {
        connected.Dispose();
        base.Dispose();
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // The loop first, so that no renewal comes after the clearing.
        await base.StopAsync(cancellationToken);
        await RenewAsync([], ClearLimit, CancellationToken.None);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        online.ConnectionOpened += OnConnectionOpened;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                long renewed = Stopwatch.GetTimestamp();
                await RenewAsync(online.ConnectedDevices, renewLimit, stoppingToken);
                await connected.WaitAsync(Renewal, stoppingToken);

                if (MinimumGap - Stopwatch.GetElapsedTime(renewed) is { } rest && rest > TimeSpan.Zero)
                {
                    await Task.Delay(rest, stoppingToken);

                    // The devices that connected during the pause are in the next renewal, so their wake-up is spent.
                    await connected.WaitAsync(TimeSpan.Zero, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
        finally
        {
            online.ConnectionOpened -= OnConnectionOpened;
        }
    }

    /// <summary>Never throws, and answers within <paramref name="limit"/> even when the store does not.</summary>
    private async Task RenewAsync(IReadOnlyCollection<ConnectedDevice> devices, TimeSpan limit, CancellationToken stoppingToken)
    {
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        cap.CancelAfter(limit);
        try
        {
            await store.RenewAsync(ConnectorInstance.Name, devices, cap.Token).WaitAsync(cap.Token);
        }
#pragma warning disable CA1031 // the database may be away for a while: log it and try again at the next renewal
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // While shutting down it was cut short on purpose.
            if (!stoppingToken.IsCancellationRequested)
            {
                LogRenewalFailed(logger, ex, devices.Count);
            }
        }
    }

    // On the listener's thread: only a wake-up.
    private void OnConnectionOpened(object? sender, EventArgs e)
    {
        try
        {
            connected.Release();
        }
        catch (SemaphoreFullException)
        {
            // A wake is already pending.
        }
        catch (ObjectDisposedException)
        {
            // Stopped.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Count} connected devices could not be written; the pages may show them as not connected.")]
    private static partial void LogRenewalFailed(ILogger logger, Exception exception, int count);
}
