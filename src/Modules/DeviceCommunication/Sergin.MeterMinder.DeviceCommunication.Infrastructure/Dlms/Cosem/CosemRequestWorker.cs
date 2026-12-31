using System.Collections.Concurrent;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sergin.Dlms.Connections;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// Sends the operator's COSEM requests to the meters connected to this Connector, or to a gateway (DCU) connected to it. It
/// claims pending requests on start, on <c>dc_cosem_request</c>, when a meter or a slot is free, and at the latest
/// every <see cref="Poll"/>: up to <see cref="MaxClaim"/> for the direct devices not already busy here, and for each gateway up
/// to its free <see cref="GatewaySlots"/>, taken before the claim. Different meters run in parallel; one meter's requests run one
/// at a time, in the order they were queued, each under the meter's <see cref="MeterSessions"/> lock.
/// <list type="number">
/// <item>How the meter is reached is judged again once the lock is held. A meter registered under a gateway since its claim is
/// not sent to on a socket of its own, and one that moved to another gateway, or cannot be used any more, not through the one
/// it was claimed for. The request fails with the reason; nothing was sent.</item>
/// <item>A meter or gateway that hung up between the claim and the send: the request goes back to pending
/// (<see cref="ICosemRequestQueue.ReleaseAsync"/>), to be claimed where the meter is connected, or to expire. The same goes for a
/// gateway that redialled: a slot is good only for the connection it was taken from.</item>
/// <item>Once the lock is held, a request the task side failed or expired meanwhile (its claim waited too long behind the
/// first-contact read, say) is not sent: <see cref="ICosemRequestQueue.StartAsync"/> finds it no longer claimed here. Starting
/// restamps the claim, so the task side's silence window counts from the start of the send.</item>
/// <item>Otherwise the request is sent and its outcome written. A meter's refusal is a result code. Any exception fails the
/// request with its message. A request is never retried here.</item>
/// <item>On shutdown, a request whose send has not started (it waits for the meter's lock, or for its turn) is handed back
/// to pending. One whose send has started, of any operation, is failed with <see cref="StoppedInFlight"/>: the meter may
/// have carried it out, and the Connector never sends a request twice. Shutdown itself is not logged as an error.</item>
/// </list>
/// A request that waits for a slot, or for a slow gateway, can outlast the task side's windows. So every <see cref="CosemOptions.TouchSeconds"/>, on a
/// timer of its own, the worker gives a sign of life to the pending requests of the gateways connected here and to the ones it
/// runs through them (<see cref="ICosemRequestQueue.TouchAsync"/>). A direct meter's requests get none.
/// <para>
/// A slot the claim left over goes to the next of the gateway's meters that is due for the Connector's own read
/// (<see cref="GatewayMeterReads"/>), one meter per slot. This loop is the only place that hands out slots, and it claims before
/// every read, so a request waits for no more than the reads that already run.
/// </para>
/// </summary>
internal sealed partial class CosemRequestWorker(
    ICosemRequestQueue queue,
    OnlineDevices online,
    MeterSessions sessions,
    IDeviceDirectory directory,
    ICosemRequestSender sender,
    CosemWorkSecrets secrets,
    GatewayMeterReads reads,
    ILogger<CosemRequestWorker> logger) : BackgroundService
{
    internal const int MaxClaim = 32;

    /// <summary>The error of a request the Connector stopped in the middle of sending.</summary>
    internal const string StoppedInFlight = "Connector stopped while the request was in flight; the meter may have carried it out.";

    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TouchInterval = TimeSpan.FromSeconds(CosemOptions.TouchSeconds);
    private static readonly TimeSpan ShutdownWrite = TimeSpan.FromSeconds(5);

    private readonly string claimedBy = ConnectorInstance.Name;
    private readonly HashSet<string> busy = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private readonly List<Task> running = [];

    // The requests claimed through a gateway and not ended yet, whatever they wait for, each with its meter's profile.
    private readonly ConcurrentDictionary<Guid, Guid> throughGateways = new();
    private readonly SemaphoreSlim freed = new(0, 1);

    public override void Dispose()
    {
        freed.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Ends with the claim loop, however that ends: without claims a sign of life would only keep requests waiting for nothing.
        using var claiming = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        Task touching = TouchRegularlyAsync(claiming.Token);
        online.SlotsOpened += OnSlotsOpened;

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
            online.SlotsOpened -= OnSlotsOpened;
            await claiming.CancelAsync();

            // Each meter's run hands back what it did not finish; none of them throws.
            await Task.WhenAll([touching, .. running]);
        }
    }

    /// <summary>
    /// Claims for the direct devices not busy here and for the free slots of the gateways, starts the runs, gives the slots left over
    /// to the meters due for a read, and answers how many requests it claimed.
    /// </summary>
    private async Task<int> ClaimAndStartAsync(CancellationToken stoppingToken)
    {
        string[] directNames;
        lock (gate)
        {
            directNames = [.. online.DirectNames.Where(name => !busy.Contains(name))];
        }

        IReadOnlyCollection<OnlineDevices.OnlineGateway> connected = online.Gateways;
        reads.Keep(connected);
        Dictionary<string, TakenSlots> gateways = TakeSlots(connected);
        try
        {
            if (directNames.Length == 0 && gateways.Count == 0)
            {
                return 0;
            }

            if (await ClaimAsync(directNames, gateways, stoppingToken) is not { } claimed)
            {
                // Whether a request waits is not known, so no slot goes to a read.
                return 0;
            }

            StartDirect(claimed.Where(work => work.GatewayName is null), stoppingToken);
            foreach (CosemWork work in claimed.Where(work => work.GatewayName is not null))
            {
                StartThroughGateway(work, gateways, stoppingToken);
            }

            StartReads(gateways.Values, stoppingToken);

            return claimed.Count;
        }
        finally
        {
            // What the claim left over. A slot given to a run is no longer in here.
            foreach (IDisposable unused in gateways.Values.SelectMany(taken => taken.Slots))
            {
                unused.Dispose();
            }
        }
    }

    /// <summary>Every slot that is free now, by gateway: taken before the claim, so two claims never count the same one.</summary>
    private static Dictionary<string, TakenSlots> TakeSlots(IReadOnlyCollection<OnlineDevices.OnlineGateway> connected)
    {
        var gateways = new Dictionary<string, TakenSlots>(StringComparer.Ordinal);
        foreach (OnlineDevices.OnlineGateway gateway in connected)
        {
            var slots = new Stack<IDisposable>();
#pragma warning disable CA2000 // the caller returns what is left of the stack, and a run returns the slot it popped
            while (gateway.Slots?.TryTake() is { } slot)
            {
                slots.Push(slot);
            }
#pragma warning restore CA2000

            if (slots.Count > 0)
            {
                gateways.Add(gateway.Name, new TakenSlots(gateway, slots));
            }
        }

        return gateways;
    }

    /// <summary>What was claimed; null when the queue could not be asked.</summary>
    private async Task<IReadOnlyList<CosemWork>?> ClaimAsync(
        string[] directNames, Dictionary<string, TakenSlots> gateways, CancellationToken stoppingToken)
    {
        GatewayCapacity[] capacities = [.. gateways.Select(gateway => new GatewayCapacity(gateway.Key, gateway.Value.Slots.Count))];
        try
        {
            return await queue.ClaimAsync(directNames, capacities, claimedBy, MaxClaim, stoppingToken);
        }
#pragma warning disable CA1031 // the database may be away for a while: log it and try again at the next wake
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogClaimFailed(logger, ex);
            return null;
        }
    }

    private void StartDirect(IEnumerable<CosemWork> claimed, CancellationToken stoppingToken)
    {
        foreach (IGrouping<string, CosemWork> meter in claimed.GroupBy(work => work.LogicalDeviceName, StringComparer.Ordinal))
        {
            CosemWork[] items = [.. meter];
            lock (gate)
            {
                busy.Add(meter.Key);
            }

            running.Add(Task.Run(() => RunMeterAsync(meter.Key, items, stoppingToken), CancellationToken.None));
        }
    }

    /// <summary>One run per request, each with a slot of its own: a slow meter holds up only what waits for the same slots.</summary>
    private void StartThroughGateway(CosemWork work, Dictionary<string, TakenSlots> gateways, CancellationToken stoppingToken)
    {
        if (!gateways.TryGetValue(work.GatewayName!, out TakenSlots? taken) || !taken.Slots.TryPop(out IDisposable? slot))
        {
            // The queue gave more than was asked for. Without a slot it is not sent.
            running.Add(ReleaseAsync(work));
            return;
        }

        // Not through Task.Run: the run queues for the meter's lock before this returns, so one meter's requests keep their order.
        throughGateways.TryAdd(work.Id, work.DeviceProfileId);
        running.Add(RunThroughGatewayAsync(work, taken.Gateway, slot, stoppingToken));
    }

    private async Task RunThroughGatewayAsync(
        CosemWork work, OnlineDevices.OnlineGateway gateway, IDisposable slot, CancellationToken stoppingToken)
    {
        try
        {
            await RunAsync(work, gateway, stoppingToken);
        }
        finally
        {
            throughGateways.TryRemove(work.Id, out _);
            slot.Dispose();
            Free();
        }
    }

    /// <summary>The Connector's own reads, in the slots no request took. The check for due meters runs beside the claims and takes none.</summary>
    private void StartReads(IEnumerable<TakenSlots> gateways, CancellationToken stoppingToken)
    {
        HashSet<Guid> busyMeters = [.. throughGateways.Values];
        foreach (TakenSlots taken in gateways)
        {
            if (reads.TryStartCheck(taken.Gateway, stoppingToken, out Task? check))
            {
                running.Add(FreeAfterAsync(check));
            }

            while (taken.Slots.Count > 0 && reads.TakeNext(taken.Gateway, busyMeters) is { } meter)
            {
                running.Add(RunReadAsync(taken.Gateway, meter, taken.Slots.Pop(), stoppingToken));
            }
        }
    }

    private async Task FreeAfterAsync(Task check)
    {
        await check;
        Free();
    }

    private async Task RunReadAsync(
        OnlineDevices.OnlineGateway gateway, GatewayMeterToRead meter, IDisposable slot, CancellationToken stoppingToken)
    {
        try
        {
            await reads.ReadAsync(gateway, meter, stoppingToken);
        }
        finally
        {
            slot.Dispose();
            Free();
        }
    }

    /// <summary>Never throws, and never holds up a claim: it has a timer of its own.</summary>
    private async Task TouchRegularlyAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TouchInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                string[] gateways = [.. online.Gateways.Select(gateway => gateway.Name)];
                Guid[] inFlight = [.. throughGateways.Keys];
                if (gateways.Length == 0 && inFlight.Length == 0)
                {
                    continue;
                }

                try
                {
                    await queue.TouchAsync(gateways, inFlight, claimedBy, stoppingToken);
                }
#pragma warning disable CA1031 // the database may be away for a while: log it and try again at the next tick
                catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    LogTouchFailed(logger, ex);
                }

                // A claim skips a row that is being touched: claim again now, not at the next poll.
                Free();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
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

                await RunAsync(items[i], through: null, stoppingToken);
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
    /// <param name="through">The gateway's connection the request was claimed for; null for a device on its own connection.</param>
    private async Task RunAsync(CosemWork work, OnlineDevices.OnlineGateway? through, CancellationToken stoppingToken)
    {
        bool sendStarted = false;
        DateTime connectedAtUtc = default;
        try
        {
            await using IAsyncDisposable session = await sessions.EnterAsync(work.LogicalDeviceName, stoppingToken);

            (DeviceEndpoint? behindGateway, string? refusal) = await ResolveAsync(work, stoppingToken);
            if (refusal is not null)
            {
                await CompleteAsync(work, new CosemSendResult(false, null, null, refusal), connectedAtUtc, CancellationToken.None);
                return;
            }

            // The meter may have hung up while the request waited for its lock: hand it back rather than fail it.
            if (!online.TryGetConnected(through?.Name ?? work.LogicalDeviceName, out DeviceConnection? connection, out connectedAtUtc)
                || through is not null && !ReferenceEquals(connection, through.Connection))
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

            // Nothing has left yet, so a gateway lost meanwhile still hands the request back.
            if (through is not null && !connection.IsConnected)
            {
                if (await ReleaseAsync(work))
                {
                    LogReleased(logger, work.Id, work.LogicalDeviceName);
                }

                return;
            }

            CosemSendResult result;
            try
            {
                sendStarted = true;
                result = await sender.SendAsync(connection, work, behindGateway, stoppingToken);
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

    /// <summary>
    /// How the device is reached now, against how it was claimed: the endpoint of a meter behind the gateway it was claimed for,
    /// null for a device on its own connection (a gateway's own request included), or why it is not sent. A profile that cannot be
    /// read is such a reason too: handed back, the request would be claimed again at once.
    /// </summary>
    private async Task<(DeviceEndpoint? BehindGateway, string? Refusal)> ResolveAsync(CosemWork work, CancellationToken stoppingToken)
    {
        try
        {
            if (work.GatewayName is null || work.GatewayName == work.LogicalDeviceName)
            {
                return (null, await directory.IsBehindGatewayAsync(work.DeviceProfileId, stoppingToken) ? DeviceProfileTexts.GatewayLinkChanged.Default : null);
            }

            // The name too: the meter's lock was taken by the name the request was queued with.
            return await directory.FindByProfileAsync(work.DeviceProfileId, stoppingToken) switch
            {
                null => (null, DeviceProfileTexts.MeterNotReady.Default),
                { Route.IsGatewayKnown: false } => (null, DeviceProfileTexts.GatewayUnknown.Default),
                { } meter when meter.Route?.GatewayName == work.GatewayName && meter.LogicalDeviceName == work.LogicalDeviceName => (meter, null),
                _ => (null, DeviceProfileTexts.GatewayLinkChanged.Default),
            };
        }
#pragma warning disable CA1031 // a link that cannot be read fails this request only; nothing was sent
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            // The error is shown to people, so the exception's own message stays in the log.
            LogResolveFailed(logger, ex, work.Id, work.LogicalDeviceName);
            return (null, DeviceProfileTexts.RequestNotSent.Default);
        }
    }

    // Never with the stopping token: the outcome must still be written on shutdown.
    private async Task CompleteAsync(CosemWork work, CosemSendResult result, DateTime connectedAtUtc, CancellationToken cancellationToken)
    {
        try
        {
            result = secrets.Hide(work, result);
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

    private void OnSlotsOpened(object? sender, EventArgs e) => Free();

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

    /// <summary>The slots taken of one gateway connection for one claim. A run pops its own.</summary>
    private sealed record TakenSlots(OnlineDevices.OnlineGateway Gateway, Stack<IDisposable> Slots);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The waiting COSEM requests could not be marked as seen; trying again shortly.")]
    private static partial void LogTouchFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Claiming COSEM requests failed; trying again shortly.")]
    private static partial void LogClaimFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "COSEM request {RequestId} for meter {LogicalDeviceName} handed back: the connection to it is closed.")]
    private static partial void LogReleased(ILogger logger, Guid requestId, string logicalDeviceName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "How to reach meter {LogicalDeviceName} could not be read; COSEM request {RequestId} is not sent.")]
    private static partial void LogResolveFailed(ILogger logger, Exception exception, Guid requestId, string logicalDeviceName);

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
