using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// Which meters behind the connected gateways (DCUs) the Connector reads by itself, and the reading of one. It hands out no slot:
/// <see cref="CosemRequestWorker"/> asks for the next meter when it has a slot no operator's request needs.
/// <list type="bullet">
/// <item>The due meters of a gateway are listed when it starts to take requests, and again every
/// <see cref="ConnectorListenerOptions.GatewayMeterCheckMinutes"/>. Between two checks nothing is added, so a meter that is taken
/// and not read waits for the next check.</item>
/// <item>A meter that did not answer, or whose read could not be recorded, is left out for
/// <see cref="ConnectorListenerOptions.GatewayMeterReadAgeHours"/>, unless its address changes. So a silent meter costs its
/// timeout about once a day, as one that answers costs its read.</item>
/// <item>All of it belongs to one connection. A gateway that redials starts anew.</item>
/// </list>
/// </summary>
internal sealed partial class GatewayMeterReads(
    IDeviceDirectory directory,
    IdentifiedDevices identified,
    MeterReader reader,
    IOptions<ConnectorListenerOptions> options,
    TimeProvider time,
    ILogger<GatewayMeterReads> logger)
{
    private static readonly TimeSpan retryFailedCheck = TimeSpan.FromMinutes(1);

    // By the id of the gateway's connection.
    private readonly Dictionary<Guid, Round> rounds = [];

    // The profiles being read now, whatever connection they are read on: an old one of the same gateway may still be busy with one.
    private readonly HashSet<Guid> reading = [];
    private readonly Lock gate = new();

    /// <summary>Forgets the connections that are not among these open ones.</summary>
    public void Keep(IReadOnlyCollection<OnlineDevices.OnlineGateway> gateways)
    {
        lock (gate)
        {
            foreach (Guid closed in rounds.Keys.Except(gateways.Select(gateway => gateway.Connection.Id)).ToArray())
            {
                rounds.Remove(closed);
            }
        }
    }

    /// <summary>Starts to list the gateway's due meters when a check is due; false when it is not. The check never throws.</summary>
    public bool TryStartCheck(OnlineDevices.OnlineGateway gateway, CancellationToken stoppingToken, [NotNullWhen(true)] out Task? check)
    {
        ArgumentNullException.ThrowIfNull(gateway);

        check = null;

        Round? round;
        Guid[] beingRead;
        lock (gate)
        {
            if (!rounds.TryGetValue(gateway.Connection.Id, out round))
            {
                round = new Round();
                rounds.Add(gateway.Connection.Id, round);
            }

            if (round.IsChecking || round.CheckedAt is { } checkedAt && time.GetElapsedTime(checkedAt) < round.NextCheckAfter)
            {
                return false;
            }

            round.IsChecking = true;
            beingRead = [.. reading];
        }

        check = CheckAsync(gateway, round, beingRead, stoppingToken);
        return true;
    }

    /// <summary>
    /// The next due meter of this gateway, which the caller must pass to <see cref="ReadAsync"/>; null when there is none. One in
    /// <paramref name="busy"/> stays in its place: it would only wait for its lock, and keep a slot meanwhile.
    /// </summary>
    public GatewayMeterToRead? TakeNext(OnlineDevices.OnlineGateway gateway, IReadOnlySet<Guid> busy)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(busy);

        lock (gate)
        {
            // The list a running check brings could still have a meter that was taken and read meanwhile.
            if (!rounds.TryGetValue(gateway.Connection.Id, out Round? round) || round.IsChecking)
            {
                return null;
            }

            int next = round.Due.FindIndex(meter => !busy.Contains(meter.ProfileId) && !reading.Contains(meter.ProfileId));
            if (next < 0)
            {
                return null;
            }

            GatewayMeterToRead taken = round.Due[next];
            round.Due.RemoveAt(next);
            reading.Add(taken.ProfileId);

            return taken;
        }
    }

    /// <summary>
    /// Reads one meter through this gateway's connection, unless it is no longer reached there. Never throws; what goes wrong is
    /// logged. On shutdown it ends early and records nothing.
    /// </summary>
    public async Task ReadAsync(OnlineDevices.OnlineGateway gateway, GatewayMeterToRead meter, CancellationToken stoppingToken)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(meter);

        GatewayRoute? tried = null;
        bool recorded = false;
        try
        {
            recorded = await reader.ReadAsync(meter.LogicalDeviceName, ResolveAsync, gateway.Connection, gateway.ConnectedAtUtc, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
#pragma warning disable CA1031 // a meter that cannot be read is logged; the others carry on
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogReadFailed(logger, ex, meter.ProfileId);
        }
        finally
        {
            End(gateway, meter.ProfileId, recorded ? null : tried);
        }

        // Called with the meter's lock held: the link, the address and the keys may have changed since the meter was listed.
        async Task<DeviceEndpoint?> ResolveAsync(CancellationToken cancellationToken)
        {
            DeviceEndpoint? endpoint = await directory.FindByProfileAsync(meter.ProfileId, cancellationToken);
            if (endpoint?.Route is not { } route || route.GatewayName != gateway.Name
                || endpoint.LogicalDeviceName != meter.LogicalDeviceName || !gateway.Connection.IsConnected)
            {
                LogNotRead(logger, meter.ProfileId);
                return null;
            }

            tried = route;
            return endpoint;
        }
    }

    /// <param name="failedAt">Where the meter was asked, when that gave no recorded read; null when it did, or it was not asked.</param>
    private void End(OnlineDevices.OnlineGateway gateway, Guid profileId, GatewayRoute? failedAt)
    {
        lock (gate)
        {
            reading.Remove(profileId);
            if (failedAt is not null && rounds.TryGetValue(gateway.Connection.Id, out Round? round))
            {
                round.Failed[AddressOf(profileId, failedAt.NetworkId, failedAt.PhysicalAddress)] = time.GetTimestamp();
            }
        }
    }

    private async Task CheckAsync(OnlineDevices.OnlineGateway gateway, Round round, Guid[] beingRead, CancellationToken stoppingToken)
    {
        TimeSpan next = retryFailedCheck;
        TimeSpan age = default;
        IReadOnlyList<GatewayMeterToRead>? due = null;
        try
        {
            var interval = TimeSpan.FromMinutes(options.Value.GatewayMeterCheckMinutes);
            next = interval < retryFailedCheck ? interval : retryFailedCheck;
            age = TimeSpan.FromHours(options.Value.GatewayMeterReadAgeHours);
            due = identified.TryGet(gateway.Name, out DeviceEndpoint? endpoint)
                ? await directory.ListMetersToReadAsync(endpoint.ProfileId, age, stoppingToken)
                : [];
            next = interval;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
#pragma warning disable CA1031 // the database may be away for a while: log it and try again soon
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogCheckFailed(logger, ex, gateway.Name);
        }

        lock (gate)
        {
            if (due is not null)
            {
                // A meter whose read ran when the check began may have been read since it was listed. If it was not, the next check has it.
                round.Due.Clear();
                round.Due.AddRange(due.Where(meter =>
                    !beingRead.Contains(meter.ProfileId)
                    && !(round.Failed.TryGetValue(AddressOf(meter.ProfileId, meter.NetworkId, meter.PhysicalAddress), out long failedAt)
                        && time.GetElapsedTime(failedAt) < age)));
            }

            round.CheckedAt = time.GetTimestamp();
            round.NextCheckAfter = next;
            round.IsChecking = false;
        }
    }

    private static (Guid ProfileId, byte NetworkId, string Address) AddressOf(Guid profileId, byte networkId, byte[] address)
        => (profileId, networkId, Convert.ToHexString(address));

    /// <summary>What is known of one connection of a gateway.</summary>
    private sealed class Round
    {
        public List<GatewayMeterToRead> Due { get; } = [];

        /// <summary>When each of these last failed, as a timestamp.</summary>
        public Dictionary<(Guid ProfileId, byte NetworkId, string Address), long> Failed { get; } = [];

        public bool IsChecking { get; set; }

        /// <summary>When the last check ended; null before the first. A timestamp, which no clock change moves.</summary>
        public long? CheckedAt { get; set; }

        public TimeSpan NextCheckAfter { get; set; }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The meters of gateway {LogicalDeviceName} that are due for a read could not be listed; trying again shortly.")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception, string logicalDeviceName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Device profile {ProfileId} is not read: it is not ready, or no longer reached through this connection of its gateway.")]
    private static partial void LogNotRead(ILogger logger, Guid profileId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Device profile {ProfileId} could not be read through its gateway.")]
    private static partial void LogReadFailed(ILogger logger, Exception exception, Guid profileId);
}
