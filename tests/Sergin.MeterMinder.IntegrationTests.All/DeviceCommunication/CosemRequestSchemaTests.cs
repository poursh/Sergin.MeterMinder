using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// <c>dc.cosem_request</c>: the columns, and the indexes that carry the concurrency rules. The partial unique index is the
/// guard for one unfinished request per meter; the run item index makes the task idempotent.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemRequestSchemaTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Model_has_cosem_request_with_columns()
    {
        IReadOnlyCollection<string> columns = await NamesAsync(
            "SELECT column_name FROM information_schema.columns WHERE table_schema = 'dc' AND table_name = 'cosem_request';");

        Assert.Equal(
            [
                "access_selector",
                "access_xml",
                "catalog_entry",
                "claimed_at_utc",
                "claimed_by",
                "class_id",
                "completed_at_utc",
                "device_profile_id",
                "dm_device_id",
                "error",
                "id",
                "index",
                "last_seen_at_utc",
                "logical_device_name",
                "obis",
                "operation",
                "requested_at_utc",
                "requested_by_user_id",
                "result_code",
                "result_xml",
                "status",
                "task_run_id",
                "task_run_item_id",
                "value_protected",
                "value_xml",
            ],
            columns.Order(StringComparer.Ordinal));

        IReadOnlyCollection<string> indexes = await NamesAsync(
            "SELECT indexname FROM pg_indexes WHERE schemaname = 'dc' AND tablename = 'cosem_request';");

        Assert.Equal(
            [
                "ix_cosem_request_device_profile_id_requested_at_utc",
                "ix_cosem_request_one_unfinished",
                "ix_cosem_request_pending",
                "ix_cosem_request_task_run_item_id",
                "pk_cosem_request",
            ],
            indexes.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Access_selection_columns_are_nullable()
    {
        IReadOnlyCollection<string> columns = await NamesAsync(
            "SELECT column_name || ' ' || data_type || ' ' || is_nullable FROM information_schema.columns "
            + "WHERE table_schema = 'dc' AND table_name = 'cosem_request' AND column_name IN ('access_selector', 'access_xml');");

        Assert.Equal(
            ["access_selector smallint YES", "access_xml text YES"],
            columns.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Partial_unique_index_refuses_second_unfinished_row()
    {
        var profile = Guid.CreateVersion7();
        await InsertAsync(profile, "pending");

        PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(profile, "claimed"));

        Assert.Equal("23505", exception.SqlState);
        Assert.Equal("ix_cosem_request_one_unfinished", exception.ConstraintName);
    }

    [Fact]
    public async Task Finished_rows_do_not_block()
    {
        var profile = Guid.CreateVersion7();
        await InsertAsync(profile, "succeeded");
        await InsertAsync(profile, "failed");
        await InsertAsync(profile, "pending");

        Assert.Equal("3", await ScalarAsync($"SELECT count(*)::text FROM dc.cosem_request WHERE device_profile_id = '{profile}';"));
    }

    [Fact]
    public async Task Run_item_is_unique()
    {
        var runItem = Guid.CreateVersion7();
        await InsertAsync(Guid.CreateVersion7(), "pending", runItem);

        PostgresException exception =
            await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(Guid.CreateVersion7(), "pending", runItem));

        Assert.Equal("23505", exception.SqlState);
        Assert.Equal("ix_cosem_request_task_run_item_id", exception.ConstraintName);
    }

    private async Task InsertAsync(Guid profileId, string status, Guid? runItemId = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // A literal statement from this class.
        command.CommandText = """
            INSERT INTO dc.cosem_request
                (id, device_profile_id, dm_device_id, logical_device_name, task_run_id, task_run_item_id,
                 operation, class_id, obis, index, status, requested_by_user_id, requested_at_utc)
            VALUES
                (@id, @profile, @device, 'LDN', @run, @item, 'get', 3, '1.0.1.8.0.255', 2, @status, @user, now());
            """;
#pragma warning restore CA2100
        Add(command, "id", Guid.CreateVersion7());
        Add(command, "profile", profileId);
        Add(command, "device", Guid.CreateVersion7());
        Add(command, "run", Guid.CreateVersion7());
        Add(command, "item", runItemId ?? Guid.CreateVersion7());
        Add(command, "status", status);
        Add(command, "user", Guid.CreateVersion7());
        await command.ExecuteNonQueryAsync();
    }

    private static void Add(DbCommand command, string name, object value)
    {
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private async Task<string?> ScalarAsync(string sql)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // A statement built from a Guid this test made.
        command.CommandText = sql;
#pragma warning restore CA2100
        return await command.ExecuteScalarAsync() as string;
    }

    private async Task<IReadOnlyCollection<string>> NamesAsync(string sql)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // A literal statement from this class.
        command.CommandText = sql;
#pragma warning restore CA2100
        await using DbDataReader reader = await command.ExecuteReaderAsync();
        var names = new List<string>();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
