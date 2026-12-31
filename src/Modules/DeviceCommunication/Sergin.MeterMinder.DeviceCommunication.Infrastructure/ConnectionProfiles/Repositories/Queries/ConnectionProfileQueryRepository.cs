using System.Data.Common;
using Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.ConnectionProfiles.Repositories.Queries;

// Every read filters deleted_at_utc IS NULL: raw SQL is not reached by EF's soft-delete query filter. The numeric columns
// are read as int, the response records' type, since Dapper binds a constructor by exact type and order.
internal sealed class ConnectionProfileQueryRepository(IDbConnectionFactory connectionFactory) : IConnectionProfileAllQueryRepository
{
    private static readonly ListQueryColumns ListColumns = new(
        ConnectionProfileListFields.Set,
        new Dictionary<string, string> { [ConnectionProfileListFields.Name] = "name" },
        searchColumns: ["name", "client_system_title"],
        tieBreaker: "id");

    public async Task<Versioned<ConnectionProfileQueryResponse>?> GetConnectionProfileById(
        ConnectionProfileId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            """
            SELECT id, name, client_sap AS clientSap, client_system_title AS clientSystemTitle,
                   security_policy::int AS securityPolicy, response_timeout AS responseTimeout, max_pdu_size AS maxPduSize,
                   is_default AS isDefault, max_parallel_associations AS maxParallelAssociations,
                   clock_time_zone AS clockTimeZone, row_version AS rowVersion
            FROM dc.connection_profile
            WHERE id = @Id AND deleted_at_utc IS NULL;
            """;

        SettingsRow? row = await connection.QuerySingleOrDefaultAsync<SettingsRow>(query, new { Id = id.Value });

        return row is null
            ? null
            : new Versioned<ConnectionProfileQueryResponse>(
                new ConnectionProfileQueryResponse(
                    row.Id, row.Name, row.ClientSap, row.ClientSystemTitle, row.SecurityPolicy, row.ResponseTimeout, row.MaxPduSize,
                    row.IsDefault, row.MaxParallelAssociations, row.ClockTimeZone),
                RowVersion.Create(row.RowVersion));
    }

    public async Task<ListQueryResponse<GetConnectionProfileListItem>> GetListAsync(
        ListQuery query, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        DynamicParameters parameters = new(new { PageSize = query.Paggination.Size.Value, Offset = query.Paggination.Skip });
        ListQuerySqlParts criteria = ListQuerySql.Apply(query, ListColumns, parameters);

        string queries =
            $"""
            SELECT count(*) FROM dc.connection_profile WHERE deleted_at_utc IS NULL{criteria.Where};

            SELECT id, name, client_sap AS clientSap, client_system_title AS clientSystemTitle,
                   security_policy::int AS securityPolicy, is_default AS isDefault
            FROM dc.connection_profile
            WHERE deleted_at_utc IS NULL{criteria.Where}
            {criteria.OrderBy}
            LIMIT @PageSize OFFSET @Offset;
            """;

        // The criteria text holds only ListColumns' expressions; every value is a parameter.
#pragma warning disable S2077
        GridReader res = await connection.QueryMultipleAsync(queries, parameters);
#pragma warning restore S2077

        int count = await res.ReadSingleAsync<int>();
        IReadOnlyCollection<GetConnectionProfileListItem> list = [.. await res.ReadAsync<GetConnectionProfileListItem>()];

        return new ListQueryResponse<GetConnectionProfileListItem>(list, count);
    }

    public async Task<AuditInfo?> GetConnectionProfileAuditAsync(ConnectionProfileId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $$"""
            SELECT {{AuditColumns.SelectSql}}, {{ScopeColumns.UnscopedSelectSql}}
            FROM dc.connection_profile
            WHERE id = @Id AND deleted_at_utc IS NULL;
            """;

        return await connection.QuerySingleOrDefaultAsync<AuditInfo>(query, new { Id = id.Value });
    }

    // The detail's columns as read; the response adds the model ids from the second statement.
    private sealed record SettingsRow(
        Guid Id, string Name, int ClientSap, string ClientSystemTitle, int SecurityPolicy, int ResponseTimeout, int MaxPduSize,
        bool IsDefault, int MaxParallelAssociations, string? ClockTimeZone, Guid RowVersion);
}
