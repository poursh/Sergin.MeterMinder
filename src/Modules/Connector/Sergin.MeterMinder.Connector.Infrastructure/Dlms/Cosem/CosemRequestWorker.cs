using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sergin.Dlms.Connections;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// Sends the operator's COSEM requests to the meters connected to this Connector. It claims up to <see cref="MaxClaim"/>
/// pending requests for the meters connected here and not already busy here, on start, on <c>cn_cosem_request</c>, when a
/// meter it worked on is free again, and at the latest every <see cref="Poll"/>. Different meters run in parallel; one
/// meter's requests run one at a time, in the order they were queued, each under the meter's <see cref="MeterSessions"/> lock.
/// <list type="number">
/// <item>A meter that hung up between the claim and the send: the request goes back to pending
/// (<see cref="ICosemRequestQueue.ReleaseAsync"/>), to be claimed where the meter is connected, or to expire.</item>
/// <item>Once the lock is held, a request the task side failed or expired meanwhile (its claim waited too long behind the
/// first-contact read, say) is not sent: <see cref="ICosemRequestQueue.StartAsync"/> finds it no longer claimed here. Starting
/// restamps the claim, so the task side's silence window counts from the start of the send.</item>
/// <item>Otherwise the request is sent and its outcome written. A meter's refusal is a result code. Any exception fails the
/// request with its message. A request is never retried here.</item>
/// <item>On shutdown, a request whose send has not started (it waits for the meter's lock, or for its turn) is handed back
/// to pending. One whose send has started, of any operation, is failed with <see cref="StoppedInFlight"/>: the meter may
/// have carried it out, and the Connector never sends a request twice. Shutdown itself is not logged as an error.</item>
/// </list>
/// </summary>
internal sealed partial class CosemRequestWorker(
    ICosemRequestQueue queue,
    OnlineDevices online,
    MeterSessions sessions,
    ICosemRequestSender sender,
    ILogger<CosemRequestWorker> logger) : BackgroundService
{
    internal const int MaxClaim = 32;

    /// <summary>The error of a request the Connector stopped in the middle of sending.</summary>
    internal const string StoppedInFlight = "Connector stopped while the request was in flight; the meter may have carried it out.";

    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShutdownWrite = TimeSpan.FromSeconds(5);

    private readonly string claimedBy = string.Create(CultureInfo.InvariantCulture, $"{Environment.MachineName}:{Environment.ProcessId}");
    private readonly HashSet<string> busy = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private readonly List<Task> running = [];
    private readonly SemaphoreSlim freed = new(0, 1);

    public override void Dispose()
    {
        freed.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                running.RemoveAll(task => task.IsCompleted);

                if (await ClaimAndStartAsync(stoppingToken) < MaxClaim)
                {
                    await WaitAsync(stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
        finally
        {
            // Each meter's run hands back what it did not finish; none of them throws.
            await Task.WhenAll(running);
        }
    }

    /// <summary>Claims for the connected meters not busy here, starts one run per meter, and answers how many it claimed.</summary>
    private async Task<int> ClaimAndStartAsync(CancellationToken stoppingToken)
    {
        string[] names;
        lock (gate)
        {
            names = [.. online.ConnectedNames.Where(name => !busy.Contains(name))];
        }

        if (names.Length == 0)
        {
            return 0;
        }

        IReadOnlyList<CosemWork> claimed;
        try
        {
            claimed = await queue.ClaimAsync(names, claimedBy, MaxClaim, stoppingToken);
        }
#pragma warning disable CA1031 // the database may be away for a while: log it and try again at the next wake
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogClaimFailed(logger, ex);
            return 0;
        }

        foreach (IGrouping<string, CosemWork> meter in claimed.GroupBy(work => work.LogicalDeviceName, StringComparer.Ordinal))
        {
            CosemWork[] items = [.. meter];
            lock (gate)
            {
                busy.Add(meter.Key);
            }

            running.Add(Task.Run(() => RunMeterAsync(meter.Key, items, stoppingToken), CancellationToken.None));
        }

        return claimed.Count;
    }

    /// <summary>Until a request may be waiting, a meter here is free again, or the poll interval passes.</summary>
    private async Task WaitAsync(CancellationToken stoppingToken)
    {
        using var wake = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        Task request = queue.WaitForWorkAsync(Poll, wake.Token);
        Task free = freed.WaitAsync(wake.Token);

        await Task.WhenAny(request, free);
        await wake.CancelAsync();

        try
        {
            await Task.WhenAll(request, free);
        }
        catch (OperationCanceledException)
        {
            // The other wait, cut short.
        }

        stoppingToken.ThrowIfCancellationRequested();
    }

    private async Task RunMeterAsync(string name, CosemWork[] items, CancellationToken stoppingToken)
    {
        try
        {
            for (int i = 0; i < items.Length; i++)
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    foreach (CosemWork unsent in items[i..])
                    {
                        await ReleaseAsync(unsent);
                    }

                    return;
                }

                await RunAsync(items[i], stoppingToken);
            }
        }
        finally
        {
            lock (gate)
            {
                busy.Remove(name);
            }

            Free();
        }
    }

    /// <summary>
    /// One request under the meter's lock. Shutdown before the send starts hands it back; shutdown after the send started fails
    /// it with <see cref="StoppedInFlight"/>, since the meter may have carried it out and a write must never be sent twice.
    /// </summary>
    private async Task RunAsync(CosemWork work, CancellationToken stoppingToken)
    {
        bool sendStarted = false;
        DateTime connectedAtUtc = default;
        try
        {
            await using IAsyncDisposable session = await sessions.EnterAsync(work.LogicalDeviceName, stoppingToken);

            // The meter may have hung up while the request waited for its lock: hand it back rather than fail it.
            if (!online.TryGetConnected(work.LogicalDeviceName, out DeviceConnection? connection, out connectedAtUtc))
            {
                if (await ReleaseAsync(work))
                {
                    LogReleased(logger, work.Id, work.LogicalDeviceName);
                }

                return;
            }

            // The task side may have given up on it while it waited for the lock: then the meter must not act on it.
            if (!await StartAsync(work, stoppingToken))
            {
                return;
            }

            CosemSendResult result;
            try
            {
                sendStarted = true;
                result = await sender.SendAsync(connection, work, stoppingToken);
            }
#pragma warning disable CA1031 // any failure to send fails this request only; the meter and every other request carry on
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                result = new CosemSendResult(false, null, null, ex.Message);
            }

            await CompleteAsync(work, result, connectedAtUtc, CancellationToken.None);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            if (sendStarted)
            {
                // Not the stopping token, which is already cancelled; capped, so a database that is away cannot hold shutdown.
                using var cap = new CancellationTokenSource(ShutdownWrite);
                await CompleteAsync(work, new CosemSendResult(false, null, null, StoppedInFlight), connectedAtUtc, cap.Token);
            }
            else
            {
                await ReleaseAsync(work);
            }
        }
    }

    // Never with the stopping token: the outcome must still be written on shutdown.
    private async Task CompleteAsync(CosemWork work, CosemSendResult result, DateTime connectedAtUtc, CancellationToken cancellationToken)
    {
        try
        {
            bool written = await queue.CompleteAsync(work.Id, claimedBy, result.Succeeded, result.ResultCode, result.ResultXml, result.Error, connectedAtUtc, cancellationToken);
            if (!written)
            {
                LogLate(logger, work.Id, work.LogicalDeviceName);
            }
            else if (result.Error is not null)
            {
                LogFailed(logger, work.Id, work.LogicalDeviceName, result.Error);
            }
            else
            {
                LogCompleted(logger, work.Id, work.LogicalDeviceName, work.Operation);
            }
        }
#pragma warning disable CA1031 // an outcome that cannot be written is logged; the task side fails the silent claim in time
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogWriteFailed(logger, ex, work.Id, work.LogicalDeviceName);
        }
    }

    /// <summary>
    /// Whether the request may be sent. A database that does not answer also means no: the row stays claimed, and the task
    /// side fails it when it goes silent, or the next request for the meter sweeps it.
    /// </summary>
    private async Task<bool> StartAsync(CosemWork work, CancellationToken stoppingToken)
    {
        try
        {
            if (await queue.StartAsync(work.Id, claimedBy, stoppingToken))
            {
                return true;
            }

            LogNotStarted(logger, work.Id, work.LogicalDeviceName);
            return false;
        }
#pragma warning disable CA1031 // a start that cannot be confirmed is not sent; the meter and every other request carry on
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogWriteFailed(logger, ex, work.Id, work.LogicalDeviceName);
            return false;
        }
    }

    private async Task<bool> ReleaseAsync(CosemWork work)
    {
        try
        {
            return await queue.ReleaseAsync(work.Id, claimedBy, CancellationToken.None);
        }
#pragma warning disable CA1031 // a claim that cannot be handed back is logged; the task side fails the silent claim in time
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogWriteFailed(logger, ex, work.Id, work.LogicalDeviceName);
            return false;
        }
    }

    private void Free()
    {
        try
        {
            freed.Release();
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Claiming COSEM requests failed; trying again shortly.")]
    private static partial void LogClaimFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "COSEM request {RequestId} for meter {LogicalDeviceName} handed back: the meter is not connected.")]
    private static partial void LogReleased(ILogger logger, Guid requestId, string logicalDeviceName);

    [LoggerMessage(Level = LogLevel.Information, Message = "COSEM request {RequestId} for meter {LogicalDeviceName} was no longer claimed here when its turn came; it is not sent.")]
    private static partial void LogNotStarted(ILogger logger, Guid requestId, string logicalDeviceName);

    [LoggerMessage(Level = LogLevel.Information, Message = "COSEM request {RequestId} ({Operation}) to meter {LogicalDeviceName} answered.")]
    private static partial void LogCompleted(ILogger logger, Guid requestId, string logicalDeviceName, CosemOperation operation);

    [LoggerMessage(Level = LogLevel.Warning, Message = "COSEM request {RequestId} to meter {LogicalDeviceName} failed: {Error}")]
    private static partial void LogFailed(ILogger logger, Guid requestId, string logicalDeviceName, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "COSEM request {RequestId} to meter {LogicalDeviceName} was no longer claimed when it finished; its outcome is dropped.")]
    private static partial void LogLate(ILogger logger, Guid requestId, string logicalDeviceName);

    [LoggerMessage(Level = LogLevel.Error, Message = "The outcome of COSEM request {RequestId} to meter {LogicalDeviceName} could not be written.")]
    private static partial void LogWriteFailed(ILogger logger, Exception exception, Guid requestId, string logicalDeviceName);
}
