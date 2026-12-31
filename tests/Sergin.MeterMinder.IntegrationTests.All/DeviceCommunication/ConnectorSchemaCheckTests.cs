using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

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
    public Task SchemaCheck_FailsNamingTheFix_WhenCnIsMissing() => AssertFailsNamingTheFixAsync("no_dc_schema");

    // A database from before the AddDevicePassword migration. Every read of a profile would fail on it, and refuse the device.
    [Fact]
    public Task SchemaCheck_FailsNamingTheFix_WhenThePasswordColumnIsMissing()
        => AssertFailsNamingTheFixAsync("old_dc_schema", "CREATE SCHEMA dc;", "CREATE TABLE dc.device_profile (id uuid PRIMARY KEY);");

    // From before AddCosemRequestValueProtected. The claim would fail on it, and no request would ever be sent.
    [Fact]
    public Task SchemaCheck_FailsNamingTheFix_WhenTheProtectedMarkIsMissing()
        => AssertFailsNamingTheFixAsync(
            "older_dc_schema",
            "CREATE SCHEMA dc;",
            "CREATE TABLE dc.device_profile (id uuid PRIMARY KEY, password bytea);",
            "CREATE TABLE dc.cosem_request (id uuid PRIMARY KEY);");

    /// <summary>Makes <paramref name="database"/> with <paramref name="schema"/>, and starts the check on it.</summary>
    private async Task AssertFailsNamingTheFixAsync(string database, params string[] schema)
    {
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
            await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS {database};", $"CREATE DATABASE {database};");
        }

        var builder = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"))
        {
            Database = database,
            Pooling = false,
        };
        await using ServiceProvider services = new ServiceCollection()
            .AddScoped<IDbConnectionFactory>(_ => new TestDatabase(builder.ConnectionString))
            .BuildServiceProvider(validateScopes: true);
        using (DbConnection connection = await new TestDatabase(builder.ConnectionString).CreateConnectionAsync())
        {
            await ExecuteAsync(connection, schema);
        }

        var check = new ConnectorSchemaCheck(services.GetRequiredService<IServiceScopeFactory>(), noWait);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => check.StartAsync(CancellationToken.None));

        Assert.Equal(
            "The dc schema is missing or out of date: start Hosts.All in Development once, or apply the Device Communication migrations.",
            error.Message);
    }

    private static async Task ExecuteAsync(DbConnection connection, params string[] statements)
    {
        foreach (string statement in statements)
        {
            await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // Constant statements: CREATE DATABASE takes no parameter.
            command.CommandText = statement;
#pragma warning restore CA2100
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed class TestDatabase(string connectionString) : IDbConnectionFactory
    {
        public async ValueTask<DbConnection> CreateConnectionAsync()
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            return connection;
        }
    }
}
