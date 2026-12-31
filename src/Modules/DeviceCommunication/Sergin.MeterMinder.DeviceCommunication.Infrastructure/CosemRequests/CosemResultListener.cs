using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Notifications;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

/// <summary>Listens on <c>dc_cosem_result</c> and raises the result signal for each request id it hears.</summary>
internal sealed class CosemResultListener : BackgroundService
{
    private readonly PgChannelListener listener;

    public CosemResultListener(string connectionString, CosemResultSignal signal, ILogger<CosemResultListener> logger) =>
        listener = new PgChannelListener(
            connectionString,
            CosemRequestStore.ResultChannel,
            payload =>
            {
                if (Guid.TryParse(payload, out Guid id))
                {
                    signal.Raise(id);
                }

                return ValueTask.CompletedTask;
            },
            logger);

    /// <summary>Completes once the first <c>LISTEN</c> has run.</summary>
    public Task Ready => listener.Ready;

    /// <summary>How many times the listener reached <c>LISTEN</c>.</summary>
    public int Listens => listener.Listens;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => listener.RunAsync(stoppingToken);
}
