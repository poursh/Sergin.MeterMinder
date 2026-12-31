using System.Data.Common;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.FirmwareObjectLists.Repositories.Queries;

// A list is absent unless its firmware copy is live: every read joins dc.firmware_version and keeps removed_at_utc IS NULL, so the
// list a removed or unknown version leaves behind is never shown. The change time is the list's own audit stamp: every change
// raises its Revision, so the list row is modified with it. Lists are neither soft deletable nor scoped. The header's
// counts read the live (deleted_at_utc IS NULL) device profiles that expect the version, with the state ObjectListStateSql
// computes; device profiles are unscoped, so no scope limits them.
internal sealed class FirmwareObjectListQueryRepository(IDbConnectionFactory connectionFactory)
    : IFirmwareObjectListQueryRepository, IDeviceObjectListReader
{
    public async Task<Versioned<FirmwareObjectListResponse>?> GetAsync(FirmwareVersionReference id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            """
            SELECT l.firmware_version_id AS id, l.source AS source, l.promoted_from_profile_id AS promotedFromProfileId,
                   l.promoted_from_device_text AS promotedFromDeviceText, l.promoted_read_at_utc AS promotedReadAtUtc,
                   COALESCE(l.modified_at_utc, l.created_at_utc) AS changedAtUtc, l.row_version AS rowVersion
            FROM dc.firmware_object_list l
            JOIN dc.firmware_version f ON f.firmware_version_id = l.firmware_version_id AND f.removed_at_utc IS NULL
            WHERE l.firmware_version_id = @Id;

            SELECT class_id AS ClassId, obis AS Obis, version AS Version
            FROM dc.firmware_cosem_object
            WHERE firmware_version_id = @Id
            ORDER BY class_id, obis COLLATE "C";
            """;

        using GridReader grid = await connection.QueryMultipleAsync(query, new { Id = id.Value });
        ListRow? row = await grid.ReadSingleOrDefaultAsync<ListRow>();

        if (row is null)
        {
            return null;
        }

        IReadOnlyList<CosemObjectRow> objects =
            [.. (await grid.ReadAsync<ObjectRow>()).Select(o => new CosemObjectRow((ushort)o.ClassId, o.Obis, (byte)o.Version))];

        return new Versioned<FirmwareObjectListResponse>(
            new FirmwareObjectListResponse(
                row.Id, row.Source, row.PromotedFromProfileId, row.PromotedFromDeviceText, row.PromotedReadAtUtc, row.ChangedAtUtc, objects),
            RowVersion.Create(row.RowVersion));
    }

    public async Task<AuditInfo?> GetAuditAsync(FirmwareVersionReference id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $$"""
            SELECT {{AuditColumns.SelectSql}}, {{ScopeColumns.UnscopedSelectSql}}
            FROM dc.firmware_object_list
            WHERE firmware_version_id = @Id
              AND EXISTS (SELECT 1 FROM dc.firmware_version f WHERE f.firmware_version_id = @Id AND f.removed_at_utc IS NULL);
            """;

        return await connection.QuerySingleOrDefaultAsync<AuditInfo>(query, new { Id = id.Value });
    }

    public async Task<FirmwareObjectListHeader?> GetHeaderAsync(Guid firmwareVersionId, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        // The counts: the live device profiles expecting this live version, and those among them whose state is Differs.
        const string query =
            $"""
            SELECT f.firmware_version_id AS firmwareVersionId, f.version AS version, f.device_model_id AS deviceModelId,
                   m.name AS modelName, m.manufacturer_id AS manufacturerId,
                   EXISTS (SELECT 1 FROM dc.firmware_object_list l WHERE l.firmware_version_id = f.firmware_version_id) AS hasList,
                   (SELECT count(*)::int FROM dc.device_profile p
                    WHERE p.expected_firmware_id = f.firmware_version_id AND p.deleted_at_utc IS NULL) AS devicesExpecting,
                   (SELECT count(*)::int FROM dc.device_profile p
                    JOIN dc.firmware_version ef ON ef.firmware_version_id = p.expected_firmware_id AND ef.removed_at_utc IS NULL
                    {ObjectListStateSql.Joins}
                    WHERE p.expected_firmware_id = f.firmware_version_id AND p.deleted_at_utc IS NULL
                      AND ({ObjectListStateSql.State}) = 'Differs') AS devicesDiffering,
                   mp.standard AS standard
            FROM dc.firmware_version f
            LEFT JOIN dc.device_model m ON m.device_model_id = f.device_model_id
            LEFT JOIN dc.device_model_profile mp ON mp.device_model_id = f.device_model_id AND mp.deleted_at_utc IS NULL
            WHERE f.firmware_version_id = @Id AND f.removed_at_utc IS NULL;
            """;

        return await connection.QuerySingleOrDefaultAsync<FirmwareObjectListHeader>(query, new { Id = firmwareVersionId });
    }

    // One statement, so one snapshot: the read record and the rows are of the same Discover. A meter that listed nothing answers
    // one row with no object.
    async Task<DeviceObjectList> IDeviceObjectListReader.GetAsync(DeviceProfileId id, CancellationToken cancellationToken)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            """
            SELECT rr.read_at_utc AS readAtUtc, rr.firmware AS firmware, o.class_id AS classId, o.obis AS obis, o.version AS version
            FROM dc.device_profile p
            JOIN dc.device_object_list_read rr ON rr.device_profile_id = p.id
            LEFT JOIN dc.cosem_object o ON o.device_profile_id = p.id
            WHERE p.id = @Id AND p.deleted_at_utc IS NULL AND rr.read_at_utc IS NOT NULL
            ORDER BY o.class_id, o.obis COLLATE "C";
            """;

        DeviceObjectRow[] rows =
        [
            .. await connection.QueryAsync<DeviceObjectRow>(new CommandDefinition(query, new { Id = id.Value }, cancellationToken: cancellationToken)),
        ];

        return rows.Length == 0
            ? new DeviceObjectList(null, null, [])
            : new DeviceObjectList(
                rows[0].ReadAtUtc,
                rows[0].Firmware,
                [.. rows.Where(row => row.Obis is not null).Select(row => new CosemObjectRow((ushort)row.ClassId!.Value, row.Obis!, (byte)row.Version!.Value))]);
    }

    private sealed record DeviceObjectRow(DateTime ReadAtUtc, string? Firmware, int? ClassId, string? Obis, short? Version);

    private sealed record ListRow(
        Guid Id,
        FirmwareObjectListSource Source,
        Guid? PromotedFromProfileId,
        string? PromotedFromDeviceText,
        DateTime? PromotedReadAtUtc,
        DateTime ChangedAtUtc,
        Guid RowVersion);

    private sealed record ObjectRow(int ClassId, string Obis, short Version);
}
