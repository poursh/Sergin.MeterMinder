using System.Data.Common;
using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.MeterProfiles;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Queries;

namespace Sergin.MeterMinder.Connector.Infrastructure.MeterProfiles.Repositories.Queries;

// The key columns are never selected: each read says only whether a key is set (encryption_key IS NOT NULL). Every read
// filters deleted_at_utc IS NULL (raw SQL is not reached by EF's soft-delete filter); the settings join reads the record's
// name whether or not it is deleted, since a profile may still point at one.
internal sealed class MeterProfileQueryRepository(IDbConnectionFactory connectionFactory) : IMeterProfileAllQueryRepository
{
    /// <summary>The status rule of <see cref="MeterProfile.Status"/>, in SQL: Ready once it has a name and all three keys.</summary>
    private const string StatusSql =
        """
        CASE WHEN p.logical_device_name IS NOT NULL AND p.encryption_key IS NOT NULL AND p.authentication_key IS NOT NULL
                  AND p.master_key IS NOT NULL
             THEN 'Ready' ELSE 'Pending' END
        """;

    private const string Columns =
        $"""
        p.id, p.logical_device_name AS logicalDeviceName, upper(encode(p.system_title, 'hex')) AS systemTitleHex,
        s.name AS connectionSettingsName, {StatusSql} AS status,
        p.encryption_key IS NOT NULL AS encryptionKeySet, p.authentication_key IS NOT NULL AS authenticationKeySet,
        p.master_key IS NOT NULL AS masterKeySet
        """;

    private static readonly ListQueryColumns ListColumns = new(
        MeterProfileListFields.Set,
        new Dictionary<string, string>
        {
            [MeterProfileListFields.LogicalDeviceName] = "p.logical_device_name",
            [MeterProfileListFields.Status] = StatusSql,
        },
        searchColumns: ["p.logical_device_name", "upper(encode(p.system_title, 'hex'))"],
        tieBreaker: "p.id");

    public async Task<Versioned<MeterProfileQueryResponse>?> GetMeterProfileById(MeterProfileId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $"""
            SELECT p.id, p.device_id AS deviceId, p.logical_device_name AS logicalDeviceName,
                   upper(encode(p.system_title, 'hex')) AS systemTitleHex, p.connection_settings_id AS connectionSettingsId,
                   s.name AS connectionSettingsName, {StatusSql} AS status,
                   p.encryption_key IS NOT NULL AS encryptionKeySet, p.authentication_key IS NOT NULL AS authenticationKeySet,
                   p.master_key IS NOT NULL AS masterKeySet, p.highest_push_counter AS highestPushCounter,
                   p.last_read_at_utc AS lastReadAtUtc, p.row_version AS rowVersion
            FROM cn.meter_profile p
            JOIN cn.connection_settings s ON s.id = p.connection_settings_id
            WHERE p.id = @Id AND p.deleted_at_utc IS NULL;
            """;

        IEnumerable<Versioned<MeterProfileQueryResponse>> rows =
            await connection.QueryAsync<MeterProfileQueryResponse, Guid, Versioned<MeterProfileQueryResponse>>(
                query,
                (profile, rowVersion) => new Versioned<MeterProfileQueryResponse>(profile, RowVersion.Create(rowVersion)),
                new { Id = id.Value },
                splitOn: "rowVersion");

        return rows.SingleOrDefault();
    }

    public async Task<ListQueryResponse<GetMeterProfileListItem>> GetListAsync(ListQuery query, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        DynamicParameters parameters = new(new { PageSize = query.Paggination.Size.Value, Offset = query.Paggination.Skip });
        ListQuerySqlParts criteria = ListQuerySql.Apply(query, ListColumns, parameters);

        string queries =
            $"""
            SELECT count(*)
            FROM cn.meter_profile p
            JOIN cn.connection_settings s ON s.id = p.connection_settings_id
            WHERE p.deleted_at_utc IS NULL{criteria.Where};

            SELECT {Columns}
            FROM cn.meter_profile p
            JOIN cn.connection_settings s ON s.id = p.connection_settings_id
            WHERE p.deleted_at_utc IS NULL{criteria.Where}
            {criteria.OrderBy}
            LIMIT @PageSize OFFSET @Offset;
            """;

        // The criteria text holds only ListColumns' expressions; every value is a parameter.
#pragma warning disable S2077
        GridReader res = await connection.QueryMultipleAsync(queries, parameters);
#pragma warning restore S2077

        int count = await res.ReadSingleAsync<int>();
        IReadOnlyCollection<GetMeterProfileListItem> list = [.. await res.ReadAsync<GetMeterProfileListItem>()];

        return new ListQueryResponse<GetMeterProfileListItem>(list, count);
    }

    public async Task<AuditInfo?> GetMeterProfileAuditAsync(MeterProfileId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $$"""
            SELECT {{AuditColumns.SelectSql}}, {{ScopeColumns.UnscopedSelectSql}}
            FROM cn.meter_profile
            WHERE id = @Id AND deleted_at_utc IS NULL;
            """;

        return await connection.QuerySingleOrDefaultAsync<AuditInfo>(query, new { Id = id.Value });
    }
}
