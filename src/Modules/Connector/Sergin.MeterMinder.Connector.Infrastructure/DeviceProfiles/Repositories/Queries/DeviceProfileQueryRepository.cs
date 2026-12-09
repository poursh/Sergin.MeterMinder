using System.Data.Common;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Queries;

namespace Sergin.MeterMinder.Connector.Infrastructure.DeviceProfiles.Repositories.Queries;

// The key columns are never selected: each read says only whether a key is set (encryption_key IS NOT NULL). Every read
// filters deleted_at_utc IS NULL (raw SQL is not reached by EF's soft-delete filter); the connection profile is a LEFT JOIN
// (a profile naming none inherits its model's) and reads the record's name whether or not it is deleted, since a profile may
// still point at one. Status and pending reason are the stored columns DeviceProfileReadiness wrote: no rule here. The device, model and manufacturer come from
// the copy of DeviceManagement's names by LEFT JOINs: a profile whose device or model the copy lacks is still read, with
// DM's id as the device text and no model; a removed model keeps its row, so its name still shows.
internal sealed class DeviceProfileQueryRepository(IDbConnectionFactory connectionFactory) : IDeviceProfileAllQueryRepository
{
    /// <summary>The stored <see cref="DeviceProfile.Status"/>, which <c>DeviceProfileReadiness</c> sets in C#.</summary>
    private const string StatusSql = "p.status";

    private const string ConnectionProfileJoin = "LEFT JOIN cn.connection_profile s ON s.id = p.connection_profile_id";

    private const string DeviceIdTextSql = "coalesce(d.device_id_text, p.device_id::text)";

    private const string CopyJoins =
        """
        LEFT JOIN cn.device d ON d.device_id = p.device_id
        LEFT JOIN cn.device_model m ON m.device_model_id = d.device_model_id
        LEFT JOIN cn.manufacturer f ON f.manufacturer_id = m.manufacturer_id
        """;

    private const string Columns =
        $"""
        p.id, {DeviceIdTextSql} AS deviceIdText, m.name AS modelName, f.name AS manufacturerName,
        p.logical_device_name AS logicalDeviceName, upper(encode(p.system_title, 'hex')) AS systemTitleHex,
        s.name AS connectionProfileName, {StatusSql} AS status, p.pending_reason AS pendingReason,
        p.encryption_key IS NOT NULL AS encryptionKeySet, p.authentication_key IS NOT NULL AS authenticationKeySet,
        p.master_key IS NOT NULL AS masterKeySet
        """;

    private static readonly ListQueryColumns ListColumns = new(
        DeviceProfileListFields.Set,
        new Dictionary<string, string>
        {
            [DeviceProfileListFields.DeviceIdText] = DeviceIdTextSql,
            [DeviceProfileListFields.ModelName] = "m.name",
            [DeviceProfileListFields.LogicalDeviceName] = "p.logical_device_name",
            [DeviceProfileListFields.Status] = StatusSql,
        },
        searchColumns: [DeviceIdTextSql, "p.logical_device_name", "m.name", "upper(encode(p.system_title, 'hex'))"],
        tieBreaker: "p.id");

    public async Task<Versioned<DeviceProfileQueryResponse>?> GetDeviceProfileById(DeviceProfileId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $"""
            SELECT p.id, p.device_id AS deviceId, {DeviceIdTextSql} AS deviceIdText, m.name AS modelName,
                   f.name AS manufacturerName, p.logical_device_name AS logicalDeviceName,
                   upper(encode(p.system_title, 'hex')) AS systemTitleHex, p.connection_profile_id AS connectionProfileId,
                   s.name AS connectionProfileName, {StatusSql} AS status, p.pending_reason AS pendingReason,
                   p.encryption_key IS NOT NULL AS encryptionKeySet, p.authentication_key IS NOT NULL AS authenticationKeySet,
                   p.master_key IS NOT NULL AS masterKeySet, p.highest_push_counter AS highestPushCounter,
                   p.last_read_at_utc AS lastReadAtUtc, p.row_version AS rowVersion
            FROM cn.device_profile p
            {ConnectionProfileJoin}
            {CopyJoins}
            WHERE p.id = @Id AND p.deleted_at_utc IS NULL;
            """;

        IEnumerable<Versioned<DeviceProfileQueryResponse>> rows =
            await connection.QueryAsync<DeviceProfileQueryResponse, Guid, Versioned<DeviceProfileQueryResponse>>(
                query,
                (profile, rowVersion) => new Versioned<DeviceProfileQueryResponse>(profile, RowVersion.Create(rowVersion)),
                new { Id = id.Value },
                splitOn: "rowVersion");

        return rows.SingleOrDefault();
    }

    public async Task<ListQueryResponse<GetDeviceProfileListItem>> GetListAsync(ListQuery query, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        DynamicParameters parameters = new(new { PageSize = query.Paggination.Size.Value, Offset = query.Paggination.Skip });
        ListQuerySqlParts criteria = ListQuerySql.Apply(query, ListColumns, parameters);

        string queries =
            $"""
            SELECT count(*)
            FROM cn.device_profile p
            {ConnectionProfileJoin}
            {CopyJoins}
            WHERE p.deleted_at_utc IS NULL{criteria.Where};

            SELECT {Columns}
            FROM cn.device_profile p
            {ConnectionProfileJoin}
            {CopyJoins}
            WHERE p.deleted_at_utc IS NULL{criteria.Where}
            {criteria.OrderBy}
            LIMIT @PageSize OFFSET @Offset;
            """;

        // The criteria text holds only ListColumns' expressions; every value is a parameter.
#pragma warning disable S2077
        GridReader res = await connection.QueryMultipleAsync(queries, parameters);
#pragma warning restore S2077

        int count = await res.ReadSingleAsync<int>();
        IReadOnlyCollection<GetDeviceProfileListItem> list = [.. await res.ReadAsync<GetDeviceProfileListItem>()];

        return new ListQueryResponse<GetDeviceProfileListItem>(list, count);
    }

    public async Task<AuditInfo?> GetDeviceProfileAuditAsync(DeviceProfileId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $$"""
            SELECT {{AuditColumns.SelectSql}}, {{ScopeColumns.UnscopedSelectSql}}
            FROM cn.device_profile
            WHERE id = @Id AND deleted_at_utc IS NULL;
            """;

        return await connection.QuerySingleOrDefaultAsync<AuditInfo>(query, new { Id = id.Value });
    }
}
