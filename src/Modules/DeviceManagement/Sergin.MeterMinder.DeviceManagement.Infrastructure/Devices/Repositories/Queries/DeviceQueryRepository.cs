using System.Data.Common;
using Sergin.MeterMinder.DeviceManagement.Application.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.GetGatewayMeters;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOverview;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Devices.Repositories.Queries;

internal sealed class DeviceQueryRepository(
    IDbConnectionFactory connectionFactory,
    ScopeFilter scopeFilter) : IDeviceAllQueryRepositoriy
{
    // The firmware state of a device, the one definition the detail, the list and the mismatch filter share. It reads three
    // aliases the query joins: d (dm.device), r (dm.device_firmware_report, left) and f_ (the expected dm.firmware_version,
    // left). Nothing about it is stored, so editing, adding or removing a version, or changing the expected one, shows at
    // the next read. The order is the FirmwareState order; the first WHEN that holds decides.
    //   NotReported       nothing reported yet.
    //   NoVersionsDefined reported, and the device's model has no live version (never a mismatch).
    //   Matches           a live version is expected and the reported text equals it (ordinal, case-sensitive: the Connector
    //                     trims the reported text, DM trims a version on save).
    //   Unknown           the reported text is no live version of the model.
    //   Differs           a live version is expected and the reported text is another live version of the model.
    //   NotExpected       the reported text is a live version of the model and none is expected.
    private const string FirmwareStateSql =
        """
        CASE
            WHEN r.device_id IS NULL THEN 'NotReported'
            WHEN NOT EXISTS (SELECT 1 FROM dm.firmware_version fv
                             WHERE fv.device_model_id = d.device_model_id AND fv.deleted_at_utc IS NULL) THEN 'NoVersionsDefined'
            WHEN f_.id IS NOT NULL AND f_.deleted_at_utc IS NULL AND f_.version = r.firmware THEN 'Matches'
            WHEN NOT EXISTS (SELECT 1 FROM dm.firmware_version fv
                             WHERE fv.device_model_id = d.device_model_id AND fv.deleted_at_utc IS NULL
                               AND fv.version = r.firmware) THEN 'Unknown'
            WHEN f_.id IS NOT NULL AND f_.deleted_at_utc IS NULL THEN 'Differs'
            ELSE 'NotExpected'
        END
        """;

    // The meter's gateway, joined as g_ only when it is live and within the caller's reach: d.gateway_id always tells that a
    // meter is registered, but the device id of a gateway in a hidden scope is not given away. A subquery, because
    // ScopeColumns.ReachSql names its columns unqualified; g_ exposes neither of them, so the outer ReachSql stays unambiguous.
    private const string VisibleGatewaySql =
        $"""
        LEFT JOIN (SELECT id, device_id FROM dm.device
                   WHERE deleted_at_utc IS NULL AND {ScopeColumns.ReachSql}) g_ ON g_.id = d.gateway_id
        """;

    // The device list's sort and filter fields, keyed by DeviceListFields. The joins are inner and on required
    // foreign keys, and the firmware joins are left joins on a primary key, so the count and the page read the same rows.
    private static readonly ListQueryColumns ListColumns = new(
        DeviceListFields.Set,
        new Dictionary<string, string>
        {
            [DeviceListFields.DeviceId] = "d.device_id",
            [DeviceListFields.DeviceModelName] = "dm_.name",
            [DeviceListFields.ManufacturerName] = "m_.name",
            [DeviceListFields.Kind] = "dm_.kind",
            [DeviceListFields.UnderGateway] = "(CASE WHEN d.gateway_id IS NULL THEN 'false' ELSE 'true' END)",
            [DeviceListFields.ManufacturerId] = "m_.id",
            [DeviceListFields.DeviceModelId] = "d.device_model_id",
            [DeviceListFields.ScopeId] = "d.scope_id",
            [DeviceListFields.CreatedAtUtc] = "d.created_at_utc",
            [DeviceListFields.FirmwareState] = $"({FirmwareStateSql})",
            [DeviceListFields.FirmwareMismatch] =
                $"(CASE WHEN ({FirmwareStateSql}) IN ('Differs', 'Unknown') THEN 'true' ELSE 'false' END)",
        },
        searchColumns: ["d.device_id", "dm_.name"],
        tieBreaker: "d.id");

    // Every read filters deleted_at_utc IS NULL (SoftDeleteColumns.NotDeletedSql) on the table it reads: raw
    // SQL is not reached by EF's soft-delete query filter. A joined table is not filtered, so a live row still
    // shows the name of a deleted row it points at. A device is scoped, so every read also applies
    // ScopeColumns.ReachSql: a device outside the current subtree or the caller's reach is not found.
    // row_version is split off into its own mapped part: DeviceQueryResponse binds through its constructor, which
    // has no parameter for it, and the version travels beside the response, not on it.
    public async Task<Versioned<DeviceQueryResponse>?> GetDeviceById(
        DeviceIntenralId Id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string queries =
           $$"""
            SELECT d.id, d.device_id AS deviceId, d.device_model_id AS deviceModelId, dm_.name AS deviceModelName,
                   m_.id AS manufacturerId, m_.name AS manufacturerName,
                   f_.id AS expectedFirmwareId, f_.version AS expectedFirmwareVersion,
                   f_.release_date AS expectedFirmwareReleaseDate,
                   r.firmware AS reportedFirmware, r.read_at_utc AS reportedFirmwareAtUtc,
                   {{FirmwareStateSql}} AS firmwareState,
                   dm_.kind,
                   d.gateway_id AS gatewayId, g_.device_id AS gatewayDeviceId,
                   d.row_version AS rowVersion
            FROM dm.device d
            JOIN dm.device_model dm_ ON dm_.id = d.device_model_id
            JOIN dm.manufacturer m_ ON m_.id = dm_.manufacturer_id
            LEFT JOIN dm.firmware_version f_ ON f_.id = d.expected_firmware_id
            LEFT JOIN dm.device_firmware_report r ON r.device_id = d.id
            {{VisibleGatewaySql}}
            WHERE d.id = @Id AND d.deleted_at_utc IS NULL AND {{ScopeColumns.ReachSql}};
            """;

        DynamicParameters parameters = ScopeColumns.AddParameters(new DynamicParameters(new { Id = Id.Value }), scopeFilter);

        IEnumerable<Versioned<DeviceQueryResponse>> rows = await connection.QueryAsync<DeviceQueryResponse, Guid, Versioned<DeviceQueryResponse>>(
            queries,
            (device, rowVersion) => new Versioned<DeviceQueryResponse>(device, RowVersion.Create(rowVersion)),
            parameters,
            splitOn: "rowVersion");

        return rows.SingleOrDefault();
    }

    // Term, Filtering and Sorting come in through ListQuerySql: only ListColumns' expressions reach the text,
    // every value is a parameter, and the same WHERE goes to the count so the total matches the filtered list.
    public async Task<ListQueryResponse<GetDeviceListItem>> GetListAsync(
        ListQuery query, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        DynamicParameters parameters = ScopeColumns.AddParameters(
            new DynamicParameters(new { PageSize = query.Paggination.Size.Value, Offset = query.Paggination.Skip }), scopeFilter);

        ListQuerySqlParts criteria = ListQuerySql.Apply(query, ListColumns, parameters);

        const string from =
            $$"""
            FROM dm.device d
            JOIN dm.device_model dm_ ON dm_.id = d.device_model_id
            JOIN dm.manufacturer m_ ON m_.id = dm_.manufacturer_id
            LEFT JOIN dm.firmware_version f_ ON f_.id = d.expected_firmware_id
            LEFT JOIN dm.device_firmware_report r ON r.device_id = d.id
            {{VisibleGatewaySql}}
            WHERE d.deleted_at_utc IS NULL AND {{ScopeColumns.ReachSql}}
            """;

        string queries =
            $"""
            SELECT count(*) {from}{criteria.Where};

            SELECT d.id, d.device_id AS deviceId, d.device_model_id AS deviceModelId, dm_.name AS deviceModelName,
                   m_.id AS manufacturerId, m_.name AS manufacturerName,
                   r.firmware AS reportedFirmware, r.read_at_utc AS reportedFirmwareAtUtc,
                   {FirmwareStateSql} AS firmwareState,
                   d.expected_firmware_id AS expectedFirmwareId, dm_.kind,
                   d.gateway_id AS gatewayId, g_.device_id AS gatewayDeviceId
            {from}{criteria.Where}
            {criteria.OrderBy}
            LIMIT @PageSize OFFSET @Offset;
            """;

        // The criteria text holds only ListColumns' expressions; every value is a parameter.
#pragma warning disable S2077
        GridReader res = await connection.QueryMultipleAsync(queries, parameters);
#pragma warning restore S2077

        int count = await res.ReadSingleAsync<int>();
        IReadOnlyCollection<GetDeviceListItem> list = [.. await res.ReadAsync<GetDeviceListItem>()];

        return new ListQueryResponse<GetDeviceListItem>(list, count);
    }

    // The count is the one read here that looks past the caller's reach, and it returns nothing but a number. It counts the
    // meters ReachSql hides rather than subtracting the list from a total, so it cannot go below zero between statements.
    public async Task<GatewayMeterRows?> GetGatewayMetersAsync(DeviceIntenralId gatewayId, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string queries =
            $$"""
            SELECT EXISTS (SELECT 1 FROM dm.device WHERE id = @GatewayId AND deleted_at_utc IS NULL AND {{ScopeColumns.ReachSql}});

            SELECT d.id, d.device_id AS deviceId, dm_.name AS deviceModelName, d.scope_id AS scopeId, d.row_version AS version
            FROM dm.device d
            JOIN dm.device_model dm_ ON dm_.id = d.device_model_id
            WHERE d.gateway_id = @GatewayId AND d.deleted_at_utc IS NULL AND {{ScopeColumns.ReachSql}}
            ORDER BY d.device_id, d.id;

            SELECT count(*)::int FROM dm.device
            WHERE gateway_id = @GatewayId AND deleted_at_utc IS NULL AND NOT ({{ScopeColumns.ReachSql}});
            """;

        DynamicParameters parameters = ScopeColumns.AddParameters(
            new DynamicParameters(new { GatewayId = gatewayId.Value }), scopeFilter);

        GridReader res = await connection.QueryMultipleAsync(queries, parameters);

        if (!await res.ReadSingleAsync<bool>())
        {
            return null;
        }

        IReadOnlyList<GatewayMeterRow> meters = [.. await res.ReadAsync<GatewayMeterRow>()];

        return new GatewayMeterRows(meters, await res.ReadSingleAsync<int>());
    }

    // Device figures are within the caller's reach, like the list; the catalog figures are not scoped, since the
    // catalog belongs to no scope.
    public async Task<DeviceOverview> GetOverviewAsync(DateTime sinceUtc, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $$"""
            SELECT
                (SELECT count(*) FROM dm.device d WHERE d.deleted_at_utc IS NULL AND {{ScopeColumns.ReachSql}})::int AS devices,
                (SELECT count(DISTINCT d.device_model_id) FROM dm.device d WHERE d.deleted_at_utc IS NULL AND {{ScopeColumns.ReachSql}})::int AS modelsInUse,
                (SELECT count(*) FROM dm.device_model WHERE deleted_at_utc IS NULL)::int AS modelsTotal,
                (SELECT count(*) FROM dm.manufacturer WHERE deleted_at_utc IS NULL)::int AS manufacturers,
                (SELECT count(*) FROM dm.device d WHERE d.deleted_at_utc IS NULL AND d.created_at_utc >= @SinceUtc AND {{ScopeColumns.ReachSql}})::int AS addedLast30Days;
            """;

        DynamicParameters parameters = ScopeColumns.AddParameters(
            new DynamicParameters(new { SinceUtc = DateTime.SpecifyKind(sinceUtc, DateTimeKind.Utc) }), scopeFilter);

        return await connection.QuerySingleAsync<DeviceOverview>(query, parameters);
    }

    public async Task<AuditInfo?> GetDeviceAuditAsync(DeviceIntenralId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $$"""
            SELECT {{AuditColumns.SelectSql}}, {{ScopeColumns.SelectSql}}
            FROM dm.device
            WHERE id = @Id AND deleted_at_utc IS NULL AND {{ScopeColumns.ReachSql}};
            """;

        DynamicParameters parameters = ScopeColumns.AddParameters(new DynamicParameters(new { Id = id.Value }), scopeFilter);

        return await connection.QuerySingleOrDefaultAsync<AuditInfo>(query, parameters);
    }
}
