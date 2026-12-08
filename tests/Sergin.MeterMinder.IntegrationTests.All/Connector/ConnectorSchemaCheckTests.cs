using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The Connector host's start check: the worker never migrates, so a database Hosts.All has not migrated stops its start with
/// a message that says what to do, rather than the listener failing on its first meter.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ConnectorSchemaCheckTests(SerginWebApiFactory<Program> factory)
{
    private static readonly IOptions<ConnectorListenerOptions> noWait = Options.Create(new ConnectorListenerOptions());

    [Fact]
    public async Task SchemaCheck_PassesWhenMigrated()
    {
        var check = new ConnectorSchemaCheck(factory.Services.GetRequiredService<IServiceScopeFactory>(), noWait);

        await check.StartAsync(CancellationToken.None);
    }

    [Fact]
    public async Task SchemaCheck_FailsNamingTheFix_WhenCnIsMissing()
    {
        const string database = "no_cn_schema";
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
            foreach (string statement in (string[])[$"DROP DATABASE IF EXISTS {database};", $"CREATE DATABASE {database};"])
            {
                await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // A constant name: CREATE DATABASE takes no parameter.
                command.CommandText = statement;
#pragma warning restore CA2100
                await command.ExecuteNonQueryAsync();
            }
        }

        var builder = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"))
        {
            Database = database,
            Pooling = false,
        };
        await using ServiceProvider services = new ServiceCollection()
            .AddScoped<IDbConnectionFactory>(_ => new EmptyDatabase(builder.ConnectionString))
            .BuildServiceProvider(validateScopes: true);
        var check = new ConnectorSchemaCheck(services.GetRequiredService<IServiceScopeFactory>(), noWait);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => check.StartAsync(CancellationToken.None));

        Assert.Equal(
            "The cn schema is missing: start Hosts.All in Development once, or apply the Connector migrations.",
            error.Message);
    }

    private sealed class EmptyDatabase(string connectionString) : IDbConnectionFactory
    {
        public async ValueTask<DbConnection> CreateConnectionAsync()
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            return connection;
        }
    }
}
