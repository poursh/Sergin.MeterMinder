using System.Data.Common;
using System.Text.Json;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.FirmwareObjectLists;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceProfiles.Repositories.Queries;

// dc.cosem_request is neither soft-deletable nor scoped, but every read joins its profile with deleted_at_utc IS NULL, so a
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
        FROM dc.cosem_request r
        JOIN dc.device_profile p ON p.id = r.device_profile_id AND p.deleted_at_utc IS NULL
        WHERE r.device_profile_id = @Id
        """;

    private const string NewestFirst = "ORDER BY r.requested_at_utc DESC, r.id DESC";

    public async Task<CosemProfileRow?> GetProfileByDeviceAsync(Guid dmDeviceId, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        // The standard is the live model profile's, Generic without one: the same rule as the profile's detail.
        const string query =
            $"""
            SELECT p.id, coalesce(mp.standard, 'generic') AS standard, p.status, p.pending_reason AS pendingReason,
                   p.last_read_at_utc AS lastReadAtUtc, coalesce(m.kind, '{DeviceKindNames.Meter}') AS kind, p.gateway_device_id AS gatewayDeviceId,
                   p.logical_device_name AS logicalDeviceName
            FROM dc.device_profile p
            LEFT JOIN dc.device_model_profile mp ON mp.device_model_id = p.device_model_id AND mp.deleted_at_utc IS NULL
            LEFT JOIN dc.device_model m ON m.device_model_id = p.device_model_id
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
            "SELECT device_id FROM dc.device_profile WHERE id = @Id AND deleted_at_utc IS NULL;",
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
                  SELECT 1 FROM dc.task_run_items i WHERE i.id = r.task_run_item_id AND i.run_id = @RunId))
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
        DeviceProfileId id, ushort classId, string obis, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        // Rows hold the OBIS as it was requested: the dashed form or the all-dots one.
        string[] spellings = [obis, obis.Replace('-', '.').Replace(':', '.').Replace('*', '.')];

        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            """
            SELECT DISTINCT ON (r."index") r."index" AS index, r.result_xml AS resultXml, r.completed_at_utc AS completedAtUtc
            FROM dc.cosem_request r
            JOIN dc.device_profile p ON p.id = r.device_profile_id AND p.deleted_at_utc IS NULL
            WHERE r.device_profile_id = @Id AND r.class_id = @ClassId AND r.obis = ANY(@Obis) AND r.operation = 'get'
              AND r.status = 'succeeded' AND r.result_xml IS NOT NULL
            ORDER BY r."index", r.completed_at_utc DESC, r.id DESC;
            """;

        // The index column is an integer; the contract's index is a byte.
        IEnumerable<ValueRow> rows = await connection.QueryAsync<ValueRow>(
            new CommandDefinition(query, new { Id = id.Value, ClassId = (int)classId, Obis = spellings }, cancellationToken: cancellationToken));

        return [.. rows.Select(row => new CosemAttributeValue((byte)row.Index, row.ResultXml, row.CompletedAtUtc))];
    }

    public async Task<CosemObjectListRow?> GetObjectListAsync(DeviceProfileId id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        // One statement, so one snapshot: a Discover or a promote that commits meanwhile cannot split a list from its read record
        // or from the other list. Both lists come as json; the access lists are jsonb already, [{"index":1,"mode":1,"selectors":[1]}].
        const string query =
            $"""
            SELECT rr.read_at_utc AS readAtUtc, rr.firmware AS readFirmware, p.reported_firmware AS reportedFirmware,
                   ef.firmware_version_id AS firmwareVersionId, ef.version AS version,
                   (SELECT coalesce(jsonb_agg(jsonb_build_object('classId', o.class_id, 'version', o.version, 'obis', o.obis,
                                                                 'attributes', o.attribute_access, 'methods', o.method_access)
                                              ORDER BY o.class_id, o.obis COLLATE "C"), '[]')::text
                    FROM dc.cosem_object o WHERE o.device_profile_id = p.id) AS objects,
                   CASE WHEN ol.firmware_version_id IS NOT NULL THEN
                       (SELECT coalesce(jsonb_agg(jsonb_build_object('classId', x.class_id, 'obis', x.obis, 'version', x.version)
                                                  ORDER BY x.class_id, x.obis COLLATE "C"), '[]')::text
                        FROM dc.firmware_cosem_object x WHERE x.firmware_version_id = ol.firmware_version_id) END AS firmwareObjects
            FROM dc.device_profile p
            LEFT JOIN dc.firmware_version ef ON ef.firmware_version_id = p.expected_firmware_id AND ef.removed_at_utc IS NULL
            {ObjectListStateSql.Joins}
            WHERE p.id = @Id AND p.deleted_at_utc IS NULL;
            """;

        ObjectListRow? row = await connection.QuerySingleOrDefaultAsync<ObjectListRow>(
            new CommandDefinition(query, new { Id = id.Value }, cancellationToken: cancellationToken));

        if (row is null)
        {
            return null;
        }

        return new CosemObjectListRow(
            row.ReadAtUtc,
            row.ReadFirmware,
            row.ReportedFirmware,
            row.FirmwareVersionId,
            row.Version,
            JsonSerializer.Deserialize<CosemDiscoveredObject[]>(row.Objects, JsonSerializerOptions.Web) ?? [],
            row.FirmwareObjects is null ? null : JsonSerializer.Deserialize<CosemObjectRow[]>(row.FirmwareObjects, JsonSerializerOptions.Web));
    }

    private sealed record ObjectListRow(
        DateTime? ReadAtUtc,
        string? ReadFirmware,
        string? ReportedFirmware,
        Guid? FirmwareVersionId,
        string? Version,
        string Objects,
        string? FirmwareObjects);

    private sealed record ValueRow(int Index, string ResultXml, DateTime CompletedAtUtc);
}
