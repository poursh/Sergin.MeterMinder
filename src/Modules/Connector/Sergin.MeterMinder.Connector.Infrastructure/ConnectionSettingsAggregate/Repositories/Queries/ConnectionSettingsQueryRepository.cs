using System.Data.Common;
using Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetOne;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Queries;

namespace Sergin.MeterMinder.Connector.Infrastructure.ConnectionSettingsAggregate.Repositories.Queries;

// Every read filters deleted_at_utc IS NULL: raw SQL is not reached by EF's soft-delete query filter. The numeric columns
// are read as int, the response records' type, since Dapper binds a constructor by exact type and order.
internal sealed class ConnectionSettingsQueryRepository(IDbConnectionFactory connectionFactory) : IConnectionSettingsAllQueryRepository
{
    private static readonly ListQueryColumns ListColumns = new(
        ConnectionSettingsListFields.Set,
        new Dictionary<string, string> { [ConnectionSettingsListFields.Name] = "name" },
        searchColumns: ["name", "client_system_title"],
        tieBreaker: "id");

    public async Task<Versioned<ConnectionSettingsQueryResponse>?> GetConnectionSettingsById(
        ConnectionSettingsId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            """
            SELECT id, name, client_sap AS clientSap, client_system_title AS clientSystemTitle,
                   security_policy::int AS securityPolicy, response_timeout AS responseTimeout, max_pdu_size AS maxPduSize,
                   is_default AS isDefault, row_version AS rowVersion
            FROM cn.connection_settings
            WHERE id = @Id AND deleted_at_utc IS NULL;

            SELECT device_model_id FROM cn.connection_settings_model WHERE connection_settings_id = @Id ORDER BY device_model_id;
            """;

        GridReader res = await connection.QueryMultipleAsync(query, new { Id = id.Value });
        SettingsRow? row = await res.ReadSingleOrDefaultAsync<SettingsRow>();
        IReadOnlyCollection<Guid> models = [.. await res.ReadAsync<Guid>()];

        return row is null
            ? null
            : new Versioned<ConnectionSettingsQueryResponse>(
                new ConnectionSettingsQueryResponse(
                    row.Id, row.Name, row.ClientSap, row.ClientSystemTitle, row.SecurityPolicy, row.ResponseTimeout, row.MaxPduSize,
                    row.IsDefault, models),
                RowVersion.Create(row.RowVersion));
    }

    public async Task<ListQueryResponse<GetConnectionSettingsListItem>> GetListAsync(
        ListQuery query, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        DynamicParameters parameters = new(new { PageSize = query.Paggination.Size.Value, Offset = query.Paggination.Skip });
        ListQuerySqlParts criteria = ListQuerySql.Apply(query, ListColumns, parameters);

        string queries =
            $"""
            SELECT count(*) FROM cn.connection_settings WHERE deleted_at_utc IS NULL{criteria.Where};

            SELECT id, name, client_sap AS clientSap, client_system_title AS clientSystemTitle,
                   security_policy::int AS securityPolicy, is_default AS isDefault
            FROM cn.connection_settings
            WHERE deleted_at_utc IS NULL{criteria.Where}
            {criteria.OrderBy}
            LIMIT @PageSize OFFSET @Offset;
            """;

        // The criteria text holds only ListColumns' expressions; every value is a parameter.
#pragma warning disable S2077
        GridReader res = await connection.QueryMultipleAsync(queries, parameters);
#pragma warning restore S2077

        int count = await res.ReadSingleAsync<int>();
        IReadOnlyCollection<GetConnectionSettingsListItem> list = [.. await res.ReadAsync<GetConnectionSettingsListItem>()];

        return new ListQueryResponse<GetConnectionSettingsListItem>(list, count);
    }

    public async Task<AuditInfo?> GetConnectionSettingsAuditAsync(ConnectionSettingsId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $$"""
            SELECT {{AuditColumns.SelectSql}}, {{ScopeColumns.UnscopedSelectSql}}
            FROM cn.connection_settings
            WHERE id = @Id AND deleted_at_utc IS NULL;
            """;

        return await connection.QuerySingleOrDefaultAsync<AuditInfo>(query, new { Id = id.Value });
    }

    // The detail's columns as read; the response adds the model ids from the second statement.
    private sealed record SettingsRow(
        Guid Id, string Name, int ClientSap, string ClientSystemTitle, int SecurityPolicy, int ResponseTimeout, int MaxPduSize,
        bool IsDefault, Guid RowVersion);
}
