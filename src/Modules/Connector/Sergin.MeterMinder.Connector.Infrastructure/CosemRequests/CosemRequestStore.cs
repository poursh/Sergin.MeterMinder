using System.Data;
using System.Data.Common;
using Ardalis.GuardClauses;
using ErrorOr;
using Npgsql;
using Sergin.MeterMinder.Connector.Application.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;

// Status and operation are stored as lower-case text, so every comparison here is lower-case. pg_notify runs inside the
// transaction: Postgres delivers it on commit, and drops it on rollback.
internal sealed class CosemRequestStore(IDbConnectionFactory connectionFactory) : ICosemRequestStore
{
    internal const string RequestChannel = "cn_cosem_request";
    internal const string ResultChannel = "cn_cosem_result";

    private const string UnfinishedIndex = "ix_cosem_request_one_unfinished";

    private const string SelectColumns =
        """
        id, device_profile_id AS deviceProfileId, dm_device_id AS dmDeviceId, logical_device_name AS logicalDeviceName,
        task_run_id AS taskRunId, task_run_item_id AS taskRunItemId, operation, class_id AS classId, obis, "index",
        catalog_entry AS catalogEntry, value_xml AS valueXml, status, result_code AS resultCode, result_xml AS resultXml,
        error, requested_by_user_id AS requestedByUserId, requested_at_utc AS requestedAtUtc, claimed_at_utc AS claimedAtUtc,
        claimed_by AS claimedBy, completed_at_utc AS completedAtUtc
        """;

    static CosemRequestStore() => AddTypeHandler(new DeviceProfileIdHandler());

    public async Task<ErrorOr<CosemRequest>> QueueAsync(CosemRequest request, CancellationToken cancellationToken)
    {
        Guard.Against.Null(request);

        using DbConnection connection = await connectionFactory.CreateConnectionAsync();
        await using DbTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            // The run comes from the item. ON CONFLICT on the run item index is the idempotency: a row already written for the
            // item stands, and the select below returns it.
            const string insert =
                """
                INSERT INTO cn.cosem_request
                    (id, device_profile_id, dm_device_id, logical_device_name, task_run_id, task_run_item_id, operation, class_id,
                     obis, "index", catalog_entry, value_xml, status, requested_by_user_id, requested_at_utc)
                SELECT @Id, @DeviceProfileId, @DmDeviceId, @LogicalDeviceName, i.run_id, @TaskRunItemId, @Operation, @ClassId,
                       @Obis, @Index, @CatalogEntry, @ValueXml, 'pending', @RequestedByUserId, @RequestedAtUtc
                FROM cn.task_run_items i
                WHERE i.id = @TaskRunItemId
                ON CONFLICT (task_run_item_id) DO NOTHING
                RETURNING id;
                """;

            Guid? inserted = await connection.ExecuteScalarAsync<Guid?>(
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
                        request.RequestedByUserId,
                        request.RequestedAtUtc,
                    },
                    transaction,
                    cancellationToken: cancellationToken));

            if (inserted is not null)
            {
                await connection.ExecuteAsync(
                    new CommandDefinition(
                        "SELECT pg_notify(@Channel, @Payload);",
                        new { Channel = RequestChannel, Payload = inserted.Value.ToString() },
                        transaction,
                        cancellationToken: cancellationToken));
            }

            CosemRequest? row = await connection.QuerySingleOrDefaultAsync<CosemRequest>(
                new CommandDefinition(
                    $"SELECT {SelectColumns} FROM cn.cosem_request WHERE task_run_item_id = @Id;",
                    new { Id = request.TaskRunItemId },
                    transaction,
                    cancellationToken: cancellationToken));

            await transaction.CommitAsync(cancellationToken);

            return row is null ? Error.NotFound("Cosem.RunItemNotFound", "The task run item does not exist.") : row;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation && exception.ConstraintName == UnfinishedIndex)
        {
            return Error.Conflict("Cosem.RequestInProgress", "The device already has a COSEM request in progress.");
        }
    }

    public async Task<CosemRequest?> FindByRunItemAsync(Guid runItemId, CancellationToken cancellationToken)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        return await connection.QuerySingleOrDefaultAsync<CosemRequest>(
            new CommandDefinition(
                $"SELECT {SelectColumns} FROM cn.cosem_request WHERE task_run_item_id = @Id;",
                new { Id = runItemId },
                cancellationToken: cancellationToken));
    }

    public async Task<CosemRequest?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        return await connection.QuerySingleOrDefaultAsync<CosemRequest>(
            new CommandDefinition(
                $"SELECT {SelectColumns} FROM cn.cosem_request WHERE id = @Id;",
                new { Id = id },
                cancellationToken: cancellationToken));
    }

    public async Task<bool> TryTransitionAsync(
        Guid id, CosemRequestStatus from, CosemRequestStatus to, string? error, CancellationToken cancellationToken)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();
        await using DbTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        const string update =
            """
            UPDATE cn.cosem_request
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

    public async Task<bool> AnyUnfinishedAsync(DeviceProfileId profile, CancellationToken cancellationToken)
    {
        Guard.Against.Null(profile);

        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        return await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(
                "SELECT EXISTS (SELECT 1 FROM cn.cosem_request WHERE device_profile_id = @Profile AND status IN ('pending','claimed'));",
                new { Profile = profile.Value },
                cancellationToken: cancellationToken));
    }

    private static string Text(CosemRequestStatus status) => status.ToString().ToLowerInvariant();

    private sealed class DeviceProfileIdHandler : TypeHandler<DeviceProfileId>
    {
        public override DeviceProfileId Parse(object value) => new((Guid)value);

        public override void SetValue(IDbDataParameter parameter, DeviceProfileId? value) => parameter.Value = value?.Value;
    }
}
