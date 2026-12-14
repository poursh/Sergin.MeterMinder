using System.Data.Common;
using System.Text.Json;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.Connector.Infrastructure.DeviceProfiles.Repositories.Queries;

// cn.cosem_request is neither soft-deletable nor scoped, but every read joins its profile with deleted_at_utc IS NULL, so a
// retired profile's history is not shown. Status and operation are stored as lower-case text; Dapper reads them into the
// enums ignoring case. Newest first by request time, ties broken by the version-7 id (also time ordered).
internal sealed class CosemRequestQueryRepository(IDbConnectionFactory connectionFactory) : ICosemRequestQueryRepository
{
    // In CosemRequestRow's constructor order: Dapper matches the record's constructor by column order and type.
    private const string Columns =
        """
        r.id, r.catalog_entry AS catalogEntry, r.operation, r.class_id AS classId, r.obis, r."index",
        r.status, r.result_code AS resultCode, r.result_xml AS resultXml, r.error,
        r.requested_by_user_id AS requestedByUserId, r.requested_at_utc AS requestedAtUtc, r.completed_at_utc AS completedAtUtc,
        r.access_selector AS accessSelector, r.access_xml AS accessXml
        """;

    private const string FromLiveProfile =
        """
        FROM cn.cosem_request r
        JOIN cn.device_profile p ON p.id = r.device_profile_id AND p.deleted_at_utc IS NULL
        WHERE r.device_profile_id = @Id
        """;

    private const string NewestFirst = "ORDER BY r.requested_at_utc DESC, r.id DESC";

    public async Task<CosemProfileRow?> GetProfileByDeviceAsync(Guid dmDeviceId, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        // The standard is the live model profile's, Generic without one: the same rule as the profile's detail.
        const string query =
            """
            SELECT p.id, coalesce(mp.standard, 'generic') AS standard, p.status, p.pending_reason AS pendingReason,
                   p.last_read_at_utc AS lastReadAtUtc
            FROM cn.device_profile p
            LEFT JOIN cn.device_model_profile mp ON mp.device_model_id = p.device_model_id AND mp.deleted_at_utc IS NULL
            WHERE p.device_id = @DmDeviceId AND p.deleted_at_utc IS NULL;
            """;

        return await connection.QuerySingleOrDefaultAsync<CosemProfileRow>(
            new CommandDefinition(query, new { DmDeviceId = dmDeviceId }, cancellationToken: cancellationToken));
    }

    public async Task<Guid?> GetDmDeviceIdAsync(DeviceProfileId id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        return await connection.ExecuteScalarAsync<Guid?>(new CommandDefinition(
            "SELECT device_id FROM cn.device_profile WHERE id = @Id AND deleted_at_utc IS NULL;",
            new { Id = id.Value },
            cancellationToken: cancellationToken));
    }

    public async Task<CosemRequestPage> GetRequestsAsync(
        DeviceProfileId id, Guid? runId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        // The current request: the one an item of the given run queued (none while the run has not written it), else the newest.
        // Then the newest finished one, for the header's connection.
        const string queries =
            $"""
            SELECT count(*) {FromLiveProfile};

            SELECT {Columns} {FromLiveProfile}
            {NewestFirst}
            LIMIT @PageSize OFFSET @Offset;

            SELECT {Columns} {FromLiveProfile}
              AND (@RunId IS NULL OR EXISTS (
                  SELECT 1 FROM cn.task_run_items i WHERE i.id = r.task_run_item_id AND i.run_id = @RunId))
            {NewestFirst}
            LIMIT 1;

            SELECT {Columns} {FromLiveProfile}
              AND r.status IN ('succeeded', 'failed', 'expired')
            {NewestFirst}
            LIMIT 1;
            """;

        GridReader result = await connection.QueryMultipleAsync(new CommandDefinition(
            queries,
            new { Id = id.Value, RunId = runId, PageSize = pageSize, Offset = (page - 1) * pageSize },
            cancellationToken: cancellationToken));

        int count = await result.ReadSingleAsync<int>();
        IReadOnlyList<CosemRequestRow> items = [.. await result.ReadAsync<CosemRequestRow>()];
        CosemRequestRow? current = await result.ReadSingleOrDefaultAsync<CosemRequestRow>();
        CosemRequestRow? latestFinished = await result.ReadSingleOrDefaultAsync<CosemRequestRow>();

        return new CosemRequestPage(items, count, current, latestFinished);
    }

    public async Task<IReadOnlyList<CosemAttributeValue>> GetLatestValuesAsync(
        DeviceProfileId id, string obis, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        // Rows hold the OBIS as it was requested: the dashed form or the all-dots one.
        string[] spellings = [obis, obis.Replace('-', '.').Replace(':', '.').Replace('*', '.')];

        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            """
            SELECT DISTINCT ON (r."index") r."index" AS index, r.result_xml AS resultXml, r.completed_at_utc AS completedAtUtc
            FROM cn.cosem_request r
            JOIN cn.device_profile p ON p.id = r.device_profile_id AND p.deleted_at_utc IS NULL
            WHERE r.device_profile_id = @Id AND r.obis = ANY(@Obis) AND r.operation = 'get'
              AND r.status = 'succeeded' AND r.result_xml IS NOT NULL
            ORDER BY r."index", r.completed_at_utc DESC, r.id DESC;
            """;

        // The index column is an integer; the contract's index is a byte.
        IEnumerable<ValueRow> rows = await connection.QueryAsync<ValueRow>(
            new CommandDefinition(query, new { Id = id.Value, Obis = spellings }, cancellationToken: cancellationToken));

        return [.. rows.Select(row => new CosemAttributeValue((byte)row.Index, row.ResultXml, row.CompletedAtUtc))];
    }

    public async Task<CosemObjectListResponse> GetObjectListAsync(DeviceProfileId id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        // The access lists are jsonb; Dapper reads them as text, [{"index":1,"mode":1}].
        const string query =
            """
            SELECT o.class_id AS classId, o.version, o.obis, o.attribute_access::text AS attributeAccess,
                   o.method_access::text AS methodAccess, o.read_at_utc AS readAtUtc
            FROM cn.cosem_object o
            JOIN cn.device_profile p ON p.id = o.device_profile_id AND p.deleted_at_utc IS NULL
            WHERE o.device_profile_id = @Id
            ORDER BY o.class_id, o.obis;
            """;

        IReadOnlyList<ObjectRow> rows = [.. await connection.QueryAsync<ObjectRow>(
            new CommandDefinition(query, new { Id = id.Value }, cancellationToken: cancellationToken))];

        return new CosemObjectListResponse(
            rows.Count == 0 ? null : rows.Max(row => row.ReadAtUtc),
            [.. rows.Select(row => new CosemDiscoveredObject(
                (ushort)row.ClassId,
                (byte)row.Version,
                row.Obis,
                JsonSerializer.Deserialize<CosemAccessItem[]>(row.AttributeAccess, JsonSerializerOptions.Web) ?? [],
                JsonSerializer.Deserialize<CosemAccessItem[]>(row.MethodAccess, JsonSerializerOptions.Web) ?? []))]);
    }

    private sealed record ObjectRow(int ClassId, short Version, string Obis, string AttributeAccess, string MethodAccess, DateTime ReadAtUtc);

    private sealed record ValueRow(int Index, string ResultXml, DateTime CompletedAtUtc);
}
