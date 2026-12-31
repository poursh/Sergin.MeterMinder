using System.Data;
using System.Data.Common;
using Ardalis.GuardClauses;
using ErrorOr;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

// Status and operation are stored as lower-case text, so every comparison here is lower-case. pg_notify runs inside the
// transaction: Postgres delivers it on commit, and drops it on rollback.
internal sealed class CosemRequestStore(IDbConnectionFactory connectionFactory) : ICosemRequestStore
{
    internal const string RequestChannel = "dc_cosem_request";
    internal const string ResultChannel = "dc_cosem_result";

    private const string UnfinishedIndex = "ix_cosem_request_one_unfinished";

    private const string SelectColumns =
        """
        id, device_profile_id AS deviceProfileId, dm_device_id AS dmDeviceId, logical_device_name AS logicalDeviceName,
        task_run_id AS taskRunId, task_run_item_id AS taskRunItemId, operation, class_id AS classId, obis, "index",
        catalog_entry AS catalogEntry, value_xml AS valueXml, value_protected AS valueProtected, access_selector AS accessSelector, access_xml AS accessXml, status, result_code AS resultCode, result_xml AS resultXml,
        error, requested_by_user_id AS requestedByUserId, requested_at_utc AS requestedAtUtc, claimed_at_utc AS claimedAtUtc,
        claimed_by AS claimedBy, completed_at_utc AS completedAtUtc
        """;

    // Why nobody took the request, by the link its profile has now: @GatewayNotConnected or @NotConnected.
    private const string UnclaimedError =
        """
        CASE WHEN EXISTS (
            SELECT 1 FROM dc.device_profile p
            WHERE p.id = cosem_request.device_profile_id AND p.deleted_at_utc IS NULL AND p.gateway_device_id IS NOT NULL)
        THEN @GatewayNotConnected ELSE @NotConnected END
        """;

    // The rows of one profile that nothing finishes any more, ended on the database's clock: pending past the unclaimed window
    // (no Connector will take it: the claim skips it too) and claimed past the silent window (from the claim, or from the
    // queueing for a claim with no stamp). Both windows start again at a sign of life from a Connector that reaches the meter's
    // gateway (last_seen_at_utc; GREATEST ignores NULL). Each changed row notifies dc_cosem_result, like any other status change.
    private const string Sweep =
        $"""
        WITH swept AS (
            UPDATE dc.cosem_request
            SET status = CASE WHEN status = 'pending' THEN 'expired' ELSE 'failed' END,
                error = CASE WHEN status = 'pending' THEN {UnclaimedError} ELSE @ConnectorSilent END,
                completed_at_utc = now()
            WHERE device_profile_id = @Profile
              AND ((status = 'pending' AND GREATEST(requested_at_utc, last_seen_at_utc) < now() - make_interval(secs => @UnclaimedSeconds))
                OR (status = 'claimed' AND GREATEST(COALESCE(claimed_at_utc, requested_at_utc), last_seen_at_utc) < now() - make_interval(secs => @SilentSeconds)))
            RETURNING id)
        SELECT pg_notify(@Channel, id::text) FROM swept;
        """;

    static CosemRequestStore() => AddTypeHandler(new DeviceProfileIdHandler());

    public async Task<ErrorOr<CosemRequest>> QueueAsync(CosemRequest request, CosemLimits limits, CancellationToken cancellationToken)
    {
        Guard.Against.Null(request);
        Guard.Against.Null(limits);

        await using DbConnection connection = await connectionFactory.CreateConnectionAsync();
        await using DbTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            // Attempts for one item queue one at a time: the item row's lock is held to commit. Without it two attempts could
            // both pass the check below, and the second would then fail on the one-unfinished index (same profile, both
            // pending) with RequestInProgress instead of finding the first attempt's row.
            Guid? lockedItem = await connection.ExecuteScalarAsync<Guid?>(
                new CommandDefinition(
                    "SELECT id FROM dc.task_run_items WHERE id = @Id FOR UPDATE;",
                    new { Id = request.TaskRunItemId },
                    transaction,
                    cancellationToken: cancellationToken));

            if (lockedItem is null)
            {
                return Error.NotFound(CosemErrorCodes.RunItemNotFound, "The task run item does not exist.");
            }

            // A retry whose own row went stale finds it ended below, and answers with that.
            await SweepAsync(connection, transaction, request.DeviceProfileId, limits, cancellationToken);

            CosemRequest? existing = await connection.QuerySingleOrDefaultAsync<CosemRequest>(
                new CommandDefinition(
                    $"SELECT {SelectColumns} FROM dc.cosem_request WHERE task_run_item_id = @Id;",
                    new { Id = request.TaskRunItemId },
                    transaction,
                    cancellationToken: cancellationToken));

            if (existing is not null)
            {
                return existing;
            }

            // The run comes from the item; the lock above guarantees no row exists for it yet. The request time is the
            // database's: the Connector's claim and the sweep measure it against now(), never against a host's clock.
            const string insert =
                """
                INSERT INTO dc.cosem_request
                    (id, device_profile_id, dm_device_id, logical_device_name, task_run_id, task_run_item_id, operation, class_id,
                     obis, "index", catalog_entry, value_xml, value_protected, access_selector, access_xml, status, requested_by_user_id, requested_at_utc)
                SELECT @Id, @DeviceProfileId, @DmDeviceId, @LogicalDeviceName, i.run_id, @TaskRunItemId, @Operation, @ClassId,
                       @Obis, @Index, @CatalogEntry, @ValueXml, @ValueProtected, @AccessSelector, @AccessXml, 'pending', @RequestedByUserId, now()
                FROM dc.task_run_items i
                WHERE i.id = @TaskRunItemId
                RETURNING id;
                """;

            Guid inserted = await connection.ExecuteScalarAsync<Guid>(
                new CommandDefinition(
                    insert,
                    new
                    {
                        request.Id,
                        DeviceProfileId = request.DeviceProfileId.Value,
                        request.DmDeviceId,
                        request.LogicalDeviceName,
                        request.TaskRunItemId,
                        Operation = request.Operation.ToString().ToLowerInvariant(),
                        request.ClassId,
                        request.Obis,
                        request.Index,
                        request.CatalogEntry,
                        request.ValueXml,
                        request.ValueProtected,
                        request.AccessSelector,
                        request.AccessXml,
                        request.RequestedByUserId,
                    },
                    transaction,
                    cancellationToken: cancellationToken));

            await connection.ExecuteAsync(
                new CommandDefinition(
                    "SELECT pg_notify(@Channel, @Payload);",
                    new { Channel = RequestChannel, Payload = inserted.ToString() },
                    transaction,
                    cancellationToken: cancellationToken));

            CosemRequest? row = await connection.QuerySingleAsync<CosemRequest>(
                new CommandDefinition(
                    $"SELECT {SelectColumns} FROM dc.cosem_request WHERE id = @Id;",
                    new { Id = inserted },
                    transaction,
                    cancellationToken: cancellationToken));

            await transaction.CommitAsync(cancellationToken);

            return row;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation && exception.ConstraintName == UnfinishedIndex)
        {
            return Error.Conflict(CosemErrorCodes.RequestInProgress, "The device already has a COSEM request in progress.");
        }
    }

    public async Task<CosemRequest?> FindByRunItemAsync(Guid runItemId, CancellationToken cancellationToken)
    {
        await using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        return await connection.QuerySingleOrDefaultAsync<CosemRequest>(
            new CommandDefinition(
                $"SELECT {SelectColumns} FROM dc.cosem_request WHERE task_run_item_id = @Id;",
                new { Id = runItemId },
                cancellationToken: cancellationToken));
    }

    public async Task<CosemRequest?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        return await connection.QuerySingleOrDefaultAsync<CosemRequest>(
            new CommandDefinition(
                $"SELECT {SelectColumns} FROM dc.cosem_request WHERE id = @Id;",
                new { Id = id },
                cancellationToken: cancellationToken));
    }

    public async Task<bool> TryTransitionAsync(
        Guid id, CosemRequestStatus from, CosemRequestStatus to, string? error, CancellationToken cancellationToken)
    {
        await using DbConnection connection = await connectionFactory.CreateConnectionAsync();
        await using DbTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        const string update =
            """
            UPDATE dc.cosem_request
            SET status = @To,
                error = COALESCE(@Error, error),
                completed_at_utc = CASE WHEN @IsFinal THEN now() ELSE completed_at_utc END
            WHERE id = @Id AND status = @From;
            """;

        int changed = await connection.ExecuteAsync(
            new CommandDefinition(
                update,
                new
                {
                    Id = id,
                    From = Text(from),
                    To = Text(to),
                    Error = error,
                    IsFinal = to is CosemRequestStatus.Succeeded or CosemRequestStatus.Failed or CosemRequestStatus.Expired
                        or CosemRequestStatus.Cancelled,
                },
                transaction,
                cancellationToken: cancellationToken));

        if (changed > 0)
        {
            await connection.ExecuteAsync(
                new CommandDefinition(
                    "SELECT pg_notify(@Channel, @Payload);",
                    new { Channel = ResultChannel, Payload = id.ToString() },
                    transaction,
                    cancellationToken: cancellationToken));
        }

        await transaction.CommitAsync(cancellationToken);

        return changed > 0;
    }

    public async Task<bool> TryFailSilentAsync(Guid id, TimeSpan limit, string error, CancellationToken cancellationToken)
    {
        await using DbConnection connection = await connectionFactory.CreateConnectionAsync();
        await using DbTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        // A claim with no stamp starts being measured now. now() is the transaction's start, the same in both statements,
        // so a row stamped here is never failed by the second one.
        await connection.ExecuteAsync(
            new CommandDefinition(
                "UPDATE dc.cosem_request SET claimed_at_utc = now() WHERE id = @Id AND status = 'claimed' AND claimed_at_utc IS NULL;",
                new { Id = id },
                transaction,
                cancellationToken: cancellationToken));

        int changed = await connection.ExecuteAsync(
            new CommandDefinition(
                """
                UPDATE dc.cosem_request
                SET status = 'failed', error = @Error, completed_at_utc = now()
                WHERE id = @Id AND status = 'claimed' AND GREATEST(claimed_at_utc, last_seen_at_utc) < now() - make_interval(secs => @Seconds);
                """,
                new { Id = id, Error = error, Seconds = limit.TotalSeconds },
                transaction,
                cancellationToken: cancellationToken));

        if (changed > 0)
        {
            await connection.ExecuteAsync(
                new CommandDefinition(
                    "SELECT pg_notify(@Channel, @Payload);",
                    new { Channel = ResultChannel, Payload = id.ToString() },
                    transaction,
                    cancellationToken: cancellationToken));
        }

        await transaction.CommitAsync(cancellationToken);

        return changed > 0;
    }

    public async Task<bool> TryExpireUnclaimedAsync(Guid id, TimeSpan limit, CancellationToken cancellationToken)
    {
        await using DbConnection connection = await connectionFactory.CreateConnectionAsync();
        await using DbTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        int changed = await connection.ExecuteAsync(
            new CommandDefinition(
                $"""
                UPDATE dc.cosem_request
                SET status = 'expired', error = {UnclaimedError}, completed_at_utc = now()
                WHERE id = @Id AND status = 'pending' AND GREATEST(requested_at_utc, last_seen_at_utc) < now() - make_interval(secs => @Seconds);
                """,
                new
                {
                    Id = id,
                    NotConnected = DeviceProfileTexts.NotConnected.Detail.Default,
                    GatewayNotConnected = DeviceProfileTexts.GatewayNotConnected.Detail.Default,
                    Seconds = limit.TotalSeconds,
                },
                transaction,
                cancellationToken: cancellationToken));

        if (changed > 0)
        {
            await connection.ExecuteAsync(
                new CommandDefinition(
                    "SELECT pg_notify(@Channel, @Payload);",
                    new { Channel = ResultChannel, Payload = id.ToString() },
                    transaction,
                    cancellationToken: cancellationToken));
        }

        await transaction.CommitAsync(cancellationToken);

        return changed > 0;
    }

    public async Task<bool> AnyUnfinishedAsync(DeviceProfileId profile, CosemLimits limits, CancellationToken cancellationToken)
    {
        Guard.Against.Null(profile);
        Guard.Against.Null(limits);

        await using DbConnection connection = await connectionFactory.CreateConnectionAsync();
        await using DbTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        await SweepAsync(connection, transaction, profile, limits, cancellationToken);

        bool any = await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(
                "SELECT EXISTS (SELECT 1 FROM dc.cosem_request WHERE device_profile_id = @Profile AND status IN ('pending','claimed'));",
                new { Profile = profile.Value },
                transaction,
                cancellationToken: cancellationToken));

        await transaction.CommitAsync(cancellationToken);

        return any;
    }

    private static Task<int> SweepAsync(
        DbConnection connection, DbTransaction transaction, DeviceProfileId profile, CosemLimits limits, CancellationToken cancellationToken)
        => connection.ExecuteAsync(
            new CommandDefinition(
                Sweep,
                new
                {
                    Profile = profile.Value,
                    UnclaimedSeconds = limits.Unclaimed.TotalSeconds,
                    SilentSeconds = limits.Silent.TotalSeconds,
                    NotConnected = DeviceProfileTexts.NotConnected.Detail.Default,
                    GatewayNotConnected = DeviceProfileTexts.GatewayNotConnected.Detail.Default,
                    ConnectorSilent = DeviceProfileTexts.ConnectorSilent.Detail.Default,
                    Channel = ResultChannel,
                },
                transaction,
                cancellationToken: cancellationToken));

    private static string Text(CosemRequestStatus status) => status.ToString().ToLowerInvariant();

    private sealed class DeviceProfileIdHandler : TypeHandler<DeviceProfileId>
    {
        public override DeviceProfileId Parse(object value) => new((Guid)value);

        public override void SetValue(IDbDataParameter parameter, DeviceProfileId? value) => parameter.Value = value?.Value;
    }
}
