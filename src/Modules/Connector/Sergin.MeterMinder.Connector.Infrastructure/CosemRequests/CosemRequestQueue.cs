using Microsoft.Extensions.Logging;
using Npgsql;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Infrastructure.Notifications;

namespace Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;

/// <summary>
/// <see cref="ICosemRequestQueue"/> over <c>cn.cosem_request</c>. Status and operation are stored as lower-case text. The
/// claim is stamped with the database's <c>now()</c>, never this host's clock: the task runner measures a silent claim on the
/// database's clock. A pending row queued longer ago than the unclaimed window (<c>CosemOptions.UnclaimedSeconds</c>, on the
/// database's clock) is never claimed: its task expired it or is gone, so it must not be sent late.
/// <see cref="WaitForWorkAsync"/> wakes on <c>cn_cosem_request</c>, over a listener started on first use.
/// </summary>
internal sealed class CosemRequestQueue : ICosemRequestQueue, IAsyncDisposable
{
    // The pick is a MATERIALIZED CTE, evaluated once. As an IN (subquery) the planner may run it again per outer row, and
    // with SKIP LOCKED each run can lock other rows: the update then claimed more than LIMIT.
    private const string Claim =
        """
        WITH picked AS MATERIALIZED (
            SELECT p.id FROM cn.cosem_request p
            WHERE p.status = 'pending' AND p.logical_device_name = ANY(@Names)
              AND p.requested_at_utc > now() - make_interval(secs => @UnclaimedSeconds)
            ORDER BY p.requested_at_utc
            LIMIT @Max
            FOR UPDATE SKIP LOCKED)
        UPDATE cn.cosem_request r
        SET status = 'claimed', claimed_by = @ClaimedBy, claimed_at_utc = now()
        FROM picked
        WHERE r.id = picked.id AND r.status = 'pending'
        RETURNING r.id AS Id, r.logical_device_name AS LogicalDeviceName, r.operation AS Operation, r.class_id AS ClassId,
                  r.obis AS Obis, r."index" AS "Index", r.value_xml AS ValueXml, r.requested_at_utc AS RequestedAtUtc;
        """;

    private readonly string connectionString;
    private readonly TimeSpan unclaimed;
    private readonly PgChannelListener listener;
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
        IReadOnlyCollection<string> names, string claimedBy, int max, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentException.ThrowIfNullOrEmpty(claimedBy);

        if (names.Count == 0 || max <= 0)
        {
            return [];
        }

        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        IEnumerable<ClaimedRow> rows = await connection.QueryAsync<ClaimedRow>(
            new CommandDefinition(
                Claim,
                new { Names = names.ToArray(), ClaimedBy = claimedBy, Max = max, UnclaimedSeconds = unclaimed.TotalSeconds },
                cancellationToken: cancellationToken));

        return [.. rows.OrderBy(r => r.RequestedAtUtc).ThenBy(r => r.Id).Select(r => r.ToWork())];
    }

    public async Task<bool> StartAsync(Guid id, string claimedBy, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);

        // Restamped: the silence window counts from the real start of the send, not from a claim that waited for the lock.
        int changed = await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE cn.cosem_request SET claimed_at_utc = now() WHERE id = @Id AND status = 'claimed' AND claimed_by = @ClaimedBy;",
                new { Id = id, ClaimedBy = claimedBy },
                cancellationToken: cancellationToken));

        return changed > 0;
    }

    public async Task<bool> CompleteAsync(
        Guid id, string claimedBy, bool succeeded, string? resultCode, string? resultXml, string? error, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        int changed = await connection.ExecuteAsync(
            new CommandDefinition(
                """
                UPDATE cn.cosem_request
                SET status = @Status, result_code = @ResultCode, result_xml = @ResultXml, error = @Error, completed_at_utc = now()
                WHERE id = @Id AND status = 'claimed' AND claimed_by = @ClaimedBy;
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

        if (changed > 0)
        {
            await NotifyAsync(connection, transaction, CosemRequestStore.ResultChannel, id, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return changed > 0;
    }

    public async Task<bool> ReleaseAsync(Guid id, string claimedBy, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        int changed = await connection.ExecuteAsync(
            new CommandDefinition(
                """
                UPDATE cn.cosem_request SET status = 'pending', claimed_by = NULL, claimed_at_utc = NULL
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

    private sealed record ClaimedRow(
        Guid Id, string LogicalDeviceName, string Operation, int ClassId, string Obis, int Index, string? ValueXml, DateTime RequestedAtUtc)
    {
        public CosemWork ToWork() => new(
            Id,
            LogicalDeviceName,
            Enum.Parse<CosemOperation>(Operation, ignoreCase: true),
            checked((ushort)ClassId),
            Obis,
            checked((byte)Index),
            ValueXml);
    }
}
