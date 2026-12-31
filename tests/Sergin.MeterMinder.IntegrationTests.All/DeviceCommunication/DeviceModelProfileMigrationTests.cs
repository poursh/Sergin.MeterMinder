using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// <c>AddDeviceModelProfiles</c> on data: the database is brought to the migration before it, filled with what the old shape
/// held, and migrated on. It runs on a scratch database in the container, so the shared one is never touched.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceModelProfileMigrationTests(SerginWebApiFactory<Program> factory)
{
    private const string Before = "20261209201004_AddDeviceManagementCopy";
    private const string After = "20261209212906_AddDeviceModelProfiles";

    [Fact]
    public async Task Migration_MovesModelDefaultsAndDropsTheTable()
    {
        string shared = factory.Services.GetRequiredService<IConfiguration>()["Sergin:ConnectionStrings:Database"]!;
        string scratchName = $"dc_mig_{Guid.NewGuid():N}";
        var scratch = new NpgsqlConnectionStringBuilder(shared) { Database = scratchName, Pooling = false };

        await ExecuteAsync(shared, $"CREATE DATABASE \"{scratchName}\";");

        try
        {
            using IServiceScope scope = factory.Services.CreateScope();
            DbContext context = Assert.IsAssignableFrom<DbContext>(scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>());
            context.Database.SetConnectionString(scratch.ConnectionString);
            IMigrator migrator = context.GetService<IMigrator>();

            await migrator.MigrateAsync(Before);

            var live = Guid.CreateVersion7();
            var deleted = Guid.CreateVersion7();
            var modelM = Guid.CreateVersion7();
            var modelGone = Guid.CreateVersion7();
            var noName = Guid.CreateVersion7();
            var keyMissing = Guid.CreateVersion7();
            var ready = Guid.CreateVersion7();
            var noCopy = Guid.CreateVersion7();
            string connection = scratch.ConnectionString;

            await InsertConnectionProfileAsync(connection, live, "live", deletedAt: false);
            await InsertConnectionProfileAsync(connection, deleted, "deleted", deletedAt: true);
            await ExecuteAsync(
                connection,
                "INSERT INTO dc.connection_profile_model (connection_profile_id, device_model_id, created_at_utc, created_by) VALUES (@a, @m, now(), @by), (@b, @n, now(), @by);",
                ("a", live), ("m", modelM), ("b", deleted), ("n", modelGone), ("by", Guid.CreateVersion7()));

            foreach (Guid device in new[] { noName, keyMissing, ready })
            {
                await ExecuteAsync(
                    connection,
                    "INSERT INTO dc.device (device_id, device_id_text, device_model_id, source_occurred_at_utc) VALUES (@d, @t, @m, now());",
                    ("d", device), ("t", device.ToString()), ("m", modelM));
            }

            await InsertDeviceProfileAsync(connection, live, noName, name: null, keys: false);
            await InsertDeviceProfileAsync(connection, live, keyMissing, name: "NAME0000000000A", keys: false);
            await InsertDeviceProfileAsync(connection, live, ready, name: "NAME0000000000B", keys: true);
            await InsertDeviceProfileAsync(connection, live, noCopy, name: null, keys: false);

            await migrator.MigrateAsync(After);

            List<(Guid Model, string Standard, Guid? Connection)> models = await ReadAsync(
                connection,
                "SELECT device_model_id, standard, connection_profile_id FROM dc.device_model_profile;",
                reader => (reader.GetGuid(0), reader.GetString(1), reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2)));
            Assert.Equal((modelM, "generic", (Guid?)live), Assert.Single(models));

            Assert.Null(await ScalarAsync(connection, "SELECT to_regclass('dc.connection_profile_model')::text;"));

            List<(Guid Device, Guid? Model, string Status, string? Reason)> profiles = await ReadAsync(
                connection,
                "SELECT device_id, device_model_id, status, pending_reason FROM dc.device_profile;",
                reader => (reader.GetGuid(0), reader.IsDBNull(1) ? (Guid?)null : reader.GetGuid(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3)));
            Assert.Equal((noName, (Guid?)modelM, "Pending", (string?)"NoName"), profiles.Single(p => p.Device == noName));
            Assert.Equal((keyMissing, (Guid?)modelM, "Pending", (string?)"KeyMissing"), profiles.Single(p => p.Device == keyMissing));
            Assert.Equal((ready, (Guid?)modelM, "Ready", (string?)null), profiles.Single(p => p.Device == ready));
            Assert.Equal((noCopy, (Guid?)null, "Pending", (string?)"NoName"), profiles.Single(p => p.Device == noCopy));
        }
        finally
        {
            await ExecuteAsync(shared, $"DROP DATABASE IF EXISTS \"{scratchName}\" WITH (FORCE);");
        }
    }

    private static Task InsertConnectionProfileAsync(string connection, Guid id, string name, bool deletedAt)
        => ExecuteAsync(
            connection,
            """
            INSERT INTO dc.connection_profile
                (id, client_sap, client_system_title, created_at_utc, created_by, deleted_at_utc, deleted_by, is_default,
                 max_pdu_size, name, response_timeout, row_version, security_policy)
            VALUES (@id, 1, 'SRG00001', now(), @by, CASE WHEN @del THEN now() END, CASE WHEN @del THEN @by END, false,
                    1024, @name, 30, gen_random_uuid(), 3);
            """,
            ("id", id), ("by", Guid.CreateVersion7()), ("del", deletedAt), ("name", name));

    private static Task InsertDeviceProfileAsync(string connection, Guid connectionProfile, Guid device, string? name, bool keys)
        => ExecuteAsync(
            connection,
            """
            INSERT INTO dc.device_profile
                (id, device_id, connection_profile_id, created_at_utc, created_by, row_version, logical_device_name,
                 encryption_key, authentication_key, master_key)
            VALUES (gen_random_uuid(), @d, @c, now(), @by, gen_random_uuid(), @name,
                    CASE WHEN @keys THEN '\x01'::bytea END, CASE WHEN @keys THEN '\x02'::bytea END, CASE WHEN @keys THEN '\x03'::bytea END);
            """,
            ("d", device), ("c", connectionProfile), ("by", Guid.CreateVersion7()), ("name", name), ("keys", keys));

    private static async Task ExecuteAsync(string connectionString, string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using NpgsqlCommand command = Command(connection, sql, parameters);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<string?> ScalarAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using NpgsqlCommand command = Command(connection, sql, []);
        return await command.ExecuteScalarAsync() as string;
    }

    private static async Task<List<T>> ReadAsync<T>(string connectionString, string sql, Func<NpgsqlDataReader, T> map)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using NpgsqlCommand command = Command(connection, sql, []);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        List<T> rows = [];
        while (await reader.ReadAsync())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, (string Name, object? Value)[] parameters)
    {
#pragma warning disable CA2100 // Statements from this class; every value is a parameter.
        var command = new NpgsqlCommand(sql, connection);
#pragma warning restore CA2100
        foreach ((string name, object? value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }
}
