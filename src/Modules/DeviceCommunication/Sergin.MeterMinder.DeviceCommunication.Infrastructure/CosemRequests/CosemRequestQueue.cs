using ErrorOr;
using Microsoft.Extensions.Logging;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Notifications;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

/// <summary>
/// <see cref="ICosemRequestQueue"/> over <c>dc.cosem_request</c>. Status and operation are stored as lower-case text. The
/// claim is stamped with the database's <c>now()</c>, never this host's clock: the task runner measures a silent claim on the
/// database's clock. A pending row queued, and last seen (<see cref="TouchAsync"/>), longer ago than the unclaimed window
/// (<c>CosemOptions.UnclaimedSeconds</c>, on the database's clock) is never claimed: its task expired it or is gone, so it must not be sent late.
/// <see cref="WaitForWorkAsync"/> wakes on <c>dc_cosem_request</c>, over a listener started on first use.
/// </summary>
internal sealed partial class CosemRequestQueue : ICosemRequestQueue, IAsyncDisposable
{
    // Pending, and queued or seen within the unclaimed window (GREATEST ignores NULL: a direct meter's request is never seen).
    private const string Claimable =
        "r.status = 'pending' AND GREATEST(r.requested_at_utc, r.last_seen_at_utc) > now() - make_interval(secs => @UnclaimedSeconds)";

    // The picks are MATERIALIZED CTEs, evaluated once. As an IN (subquery) the planner may run them again per outer row, and
    // with SKIP LOCKED each run can lock other rows: the update then claimed more than LIMIT. Two of them, because Postgres
    // takes no FOR UPDATE inside a UNION. The way to a meter is its profile's link now, not the name of an open connection: a
    // meter under a gateway is never picked by its own name, whatever socket it still has.
    private const string Claim =
        $"""
        WITH direct AS MATERIALIZED (
            SELECT r.id FROM dc.cosem_request r
            JOIN dc.device_profile p ON p.id = r.device_profile_id AND p.deleted_at_utc IS NULL
            WHERE {Claimable} AND p.gateway_device_id IS NULL AND r.logical_device_name = ANY(@Names)
            ORDER BY r.requested_at_utc
            LIMIT @Max
            FOR UPDATE OF r SKIP LOCKED),
        behind AS MATERIALIZED (
            SELECT q.id, g.name FROM unnest(@Gateways, @Slots) AS g(name, slots)
            CROSS JOIN LATERAL (
                SELECT r.id FROM dc.cosem_request r
                JOIN dc.device_profile p ON p.id = r.device_profile_id AND p.deleted_at_utc IS NULL
                LEFT JOIN dc.device_profile gp ON gp.device_id = p.gateway_device_id AND gp.deleted_at_utc IS NULL
                WHERE {Claimable}
                  AND (gp.logical_device_name = g.name OR (p.gateway_device_id IS NULL AND r.logical_device_name = g.name))
                ORDER BY r.requested_at_utc
                LIMIT g.slots
                FOR UPDATE OF r SKIP LOCKED) q)
        UPDATE dc.cosem_request r
        SET status = 'claimed', claimed_by = @ClaimedBy, claimed_at_utc = now()
        FROM (SELECT id, NULL::text AS gateway FROM direct UNION ALL SELECT id, name FROM behind) picked
        WHERE r.id = picked.id AND r.status = 'pending'
        RETURNING r.id AS Id, r.device_profile_id AS DeviceProfileId, r.logical_device_name AS LogicalDeviceName,
                  r.operation AS Operation, r.class_id AS ClassId, r.obis AS Obis, r."index" AS "Index", r.value_xml AS ValueXml,
                  r.access_selector AS AccessSelector, r.access_xml AS AccessXml, r.requested_at_utc AS RequestedAtUtc,
                  picked.gateway AS GatewayName, r.value_protected AS ValueProtected,
                  (SELECT m.standard FROM dc.device_profile p
                   JOIN dc.device_model_profile m ON m.device_model_id = p.device_model_id AND m.deleted_at_utc IS NULL
                   WHERE p.id = r.device_profile_id AND p.deleted_at_utc IS NULL) AS Standard;
        """;

    // A stale request is never brought back: its task gave up on it, or is gone. SKIP LOCKED, so that this waits for no other
    // writer: a row being claimed or finished needs no sign of life, and the next touch finds one that still does.
    private const string Touch =
        $"""
        WITH waiting AS MATERIALIZED (
            SELECT r.id FROM dc.cosem_request r
            JOIN dc.device_profile p ON p.id = r.device_profile_id AND p.deleted_at_utc IS NULL
            LEFT JOIN dc.device_profile gp ON gp.device_id = p.gateway_device_id AND gp.deleted_at_utc IS NULL
            WHERE {Claimable}
              AND (gp.logical_device_name = ANY(@Gateways) OR (p.gateway_device_id IS NULL AND r.logical_device_name = ANY(@Gateways)))
            FOR UPDATE OF r SKIP LOCKED),
        running AS MATERIALIZED (
            SELECT r.id FROM dc.cosem_request r
            WHERE r.id = ANY(@InFlight) AND r.status = 'claimed' AND r.claimed_by = @ClaimedBy
            FOR UPDATE OF r SKIP LOCKED)
        UPDATE dc.cosem_request r SET last_seen_at_utc = now()
        FROM (SELECT id FROM waiting UNION ALL SELECT id FROM running) alive
        WHERE r.id = alive.id AND r.status IN ('pending', 'claimed');
        """;

    private readonly string connectionString;
    private readonly TimeSpan unclaimed;
    private readonly PgChannelListener listener;
    private readonly ILogger<CosemRequestQueue> logger;
    private readonly SemaphoreSlim work = new(0, 1);
    private readonly CancellationTokenSource stop = new();
    private readonly Lock gate = new();
    private Task? listening;

    public CosemRequestQueue(string connectionString, TimeSpan unclaimed, ILogger<CosemRequestQueue> logger)
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(unclaimed, TimeSpan.Zero);

        this.connectionString = connectionString;
        this.unclaimed = unclaimed;
        this.logger = logger;
        listener = new PgChannelListener(
            connectionString,
            CosemRequestStore.RequestChannel,
            _ =>
            {
                Wake();
                return ValueTask.CompletedTask;
            },
            logger);
    }

    /// <summary>Completes once the request listener's first <c>LISTEN</c> has run.</summary>
    internal Task ListenerReady => listener.Ready;

    public async Task<IReadOnlyList<CosemWork>> ClaimAsync(
        IReadOnlyCollection<string> directNames, IReadOnlyCollection<GatewayCapacity> gateways, string claimedBy, int max, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directNames);
        ArgumentNullException.ThrowIfNull(gateways);
        ArgumentException.ThrowIfNullOrEmpty(claimedBy);

        if ((directNames.Count == 0 || max <= 0) && gateways.Count == 0)
        {
            return [];
        }

        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        IEnumerable<ClaimedRow> rows = await connection.QueryAsync<ClaimedRow>(
            new CommandDefinition(
                Claim,
                new
                {
                    Names = directNames.ToArray(),
                    Gateways = gateways.Select(gateway => gateway.GatewayName).ToArray(),
                    Slots = gateways.Select(gateway => gateway.FreeSlots).ToArray(),
                    ClaimedBy = claimedBy,
                    Max = Math.Max(max, 0),
                    UnclaimedSeconds = unclaimed.TotalSeconds,
                },
                cancellationToken: cancellationToken));

        return [.. rows.OrderBy(r => r.RequestedAtUtc).ThenBy(r => r.Id).Select(r => r.ToWork())];
    }

    public async Task TouchAsync(
        IReadOnlyCollection<string> gatewayNames, IReadOnlyCollection<Guid> inFlight, string claimedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(gatewayNames);
        ArgumentNullException.ThrowIfNull(inFlight);
        ArgumentException.ThrowIfNullOrEmpty(claimedBy);

        if (gatewayNames.Count == 0 && inFlight.Count == 0)
        {
            return;
        }

        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        await connection.ExecuteAsync(
            new CommandDefinition(
                Touch,
                new { Gateways = gatewayNames.ToArray(), InFlight = inFlight.ToArray(), ClaimedBy = claimedBy, UnclaimedSeconds = unclaimed.TotalSeconds },
                cancellationToken: cancellationToken));
    }

    public async Task<bool> StartAsync(Guid id, string claimedBy, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);

        // Restamped: the silence window counts from the real start of the send, not from a claim that waited for the lock.
        int changed = await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE dc.cosem_request SET claimed_at_utc = now() WHERE id = @Id AND status = 'claimed' AND claimed_by = @ClaimedBy;",
                new { Id = id, ClaimedBy = claimedBy },
                cancellationToken: cancellationToken));

        return changed > 0;
    }

    public async Task<bool> CompleteAsync(
        Guid id, string claimedBy, bool succeeded, string? resultCode, string? resultXml, string? error, DateTime connectedAtUtc, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        CompletedRow? completed = await connection.QuerySingleOrDefaultAsync<CompletedRow>(
            new CommandDefinition(
                """
                UPDATE dc.cosem_request
                SET status = @Status, result_code = @ResultCode, result_xml = @ResultXml, error = @Error, completed_at_utc = now()
                WHERE id = @Id AND status = 'claimed' AND claimed_by = @ClaimedBy
                RETURNING device_profile_id AS DeviceProfileId, operation AS Operation, class_id AS ClassId, obis AS Obis,
                          "index" AS "Index", completed_at_utc AS CompletedAtUtc;
                """,
                new
                {
                    Id = id,
                    ClaimedBy = claimedBy,
                    Status = succeeded ? "succeeded" : "failed",
                    ResultCode = resultCode,
                    ResultXml = resultXml,
                    Error = error,
                },
                transaction,
                cancellationToken: cancellationToken));

        if (completed is not null)
        {
            // The meter's object list is stored with the completion: both or neither.
            if (succeeded && resultXml is not null && completed.ListsObjects())
            {
                await StoreObjectListAsync(connection, transaction, id, completed, resultXml, connectedAtUtc, cancellationToken);
            }

            await NotifyAsync(connection, transaction, CosemRequestStore.ResultChannel, id, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return completed is not null;
    }

    public async Task<bool> ReleaseAsync(Guid id, string claimedBy, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        int changed = await connection.ExecuteAsync(
            new CommandDefinition(
                """
                UPDATE dc.cosem_request SET status = 'pending', claimed_by = NULL, claimed_at_utc = NULL
                WHERE id = @Id AND status = 'claimed' AND claimed_by = @ClaimedBy;
                """,
                new { Id = id, ClaimedBy = claimedBy },
                transaction,
                cancellationToken: cancellationToken));

        // Pending again: a Connector that holds the meter now (it may have redialled to another instance) can claim it.
        if (changed > 0)
        {
            await NotifyAsync(connection, transaction, CosemRequestStore.RequestChannel, id, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return changed > 0;
    }

    public async Task WaitForWorkAsync(TimeSpan max, CancellationToken cancellationToken)
    {
        EnsureListening();
        await work.WaitAsync(max, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();

        Task? running;
        lock (gate)
        {
            running = listening;
        }

        if (running is not null)
        {
            await running;
        }

        stop.Dispose();
        work.Dispose();
    }

    private static Task<int> NotifyAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, string channel, Guid id, CancellationToken cancellationToken)
        => connection.ExecuteAsync(
            new CommandDefinition(
                "SELECT pg_notify(@Channel, @Payload);",
                new { Channel = channel, Payload = id.ToString() },
                transaction,
                cancellationToken: cancellationToken));

    // A list the meter returned malformed is logged and dropped: the request still succeeded, and the rows kept are the last good list.
    private async Task StoreObjectListAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid id,
        CompletedRow completed,
        string resultXml,
        DateTime connectedAtUtc,
        CancellationToken cancellationToken)
    {
        ErrorOr<Success> replaced = await ObjectListStore.ReplaceAsync(
            connection, transaction, completed.DeviceProfileId, resultXml, connectedAtUtc, completed.CompletedAtUtc, cancellationToken);
        if (replaced.IsError)
        {
            LogObjectListMalformed(logger, id, replaced.FirstError.Description);
        }
    }

    [LoggerMessage(
        EventName = "device-communication.cosem.object_list_malformed", Level = LogLevel.Warning,
        Message = "device-communication.cosem.object_list_malformed: the object list of request {RequestId} could not be read ({Error}); nothing is stored.")]
    private static partial void LogObjectListMalformed(ILogger logger, Guid requestId, string error);

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private void EnsureListening()
    {
        lock (gate)
        {
            listening ??= Task.Run(() => listener.RunAsync(stop.Token), CancellationToken.None);
        }
    }

    // A wake that finds one already pending is dropped: the waiter claims everything pending when it wakes.
    private void Wake()
    {
        try
        {
            work.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already awake.
        }
        catch (ObjectDisposedException)
        {
            // Disposed while a notification arrived.
        }
    }

    private sealed record CompletedRow(Guid DeviceProfileId, string Operation, int ClassId, string Obis, int Index, DateTime CompletedAtUtc)
    {
        public bool ListsObjects() =>
            string.Equals(Operation, "get", StringComparison.OrdinalIgnoreCase)
            && ClassId is >= 0 and <= ushort.MaxValue && Index is >= 0 and <= byte.MaxValue
            && CosemObjectListAddress.Matches((ushort)ClassId, Obis, (byte)Index);
    }

    private sealed record ClaimedRow(
        Guid Id,
        Guid DeviceProfileId,
        string LogicalDeviceName,
        string Operation,
        int ClassId,
        string Obis,
        int Index,
        string? ValueXml,
        short? AccessSelector,
        string? AccessXml,
        DateTime RequestedAtUtc,
        string? GatewayName,
        bool ValueProtected,
        string? Standard)
    {
        public CosemWork ToWork() => new(
            Id,
            DeviceProfileId,
            LogicalDeviceName,
            Enum.Parse<CosemOperation>(Operation, ignoreCase: true),
            checked((ushort)ClassId),
            Obis,
            checked((byte)Index),
            ValueXml,
            AccessSelector is { } selector ? checked((byte)selector) : null,
            AccessXml,
            GatewayName,
            ValueProtected,
            Standard);
    }
}
