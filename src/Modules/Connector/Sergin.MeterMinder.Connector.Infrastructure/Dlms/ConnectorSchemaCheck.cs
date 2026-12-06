using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// The first thing the listener does at start: the Connector host never migrates (Hosts.All applies the <c>cn</c> migrations),
/// so a database that lacks them stops start here with what to do, rather than failing on the first meter that dials in.
/// The connection factory is scoped, so the check opens a scope of its own.
/// </summary>
internal sealed class ConnectorSchemaCheck(IServiceScopeFactory scopes) : IHostedService
{
    internal const string MissingMessage =
        "The cn schema is missing: start Hosts.All in Development once, or apply the Connector migrations.";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = scopes.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT to_regclass('cn.meter_profile') IS NOT NULL;";

        if (await command.ExecuteScalarAsync(cancellationToken) is not true)
        {
            throw new InvalidOperationException(MissingMessage);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
