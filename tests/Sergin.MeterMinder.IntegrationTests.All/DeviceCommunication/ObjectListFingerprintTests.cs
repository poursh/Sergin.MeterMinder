using System.Data.Common;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The stored object list fingerprints (<c>objects_fingerprint</c> on <c>dc.firmware_object_list</c> and
/// <c>dc.device_object_list_read</c>): the triggers keep each one equal to <c>dc.object_list_fingerprint</c> over its owner's
/// rows after every write, whoever writes. Owners are fresh ids: the object tables have no foreign key to a profile or a
/// firmware copy.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ObjectListFingerprintTests(SerginWebApiFactory<Program> factory)
{
    private const string TwoObjects = """
        <Array Qty="02"><Structure Qty="04"><UInt16 Value="0008" /><UInt8 Value="00" /><OctetString Value="0000010000FF" />
        <Structure Qty="02"><Array Qty="00" /><Array Qty="00" /></Structure></Structure>
        <Structure Qty="04"><UInt16 Value="0003" /><UInt8 Value="00" /><OctetString Value="0100010800FF" />
        <Structure Qty="02"><Array Qty="00" /><Array Qty="00" /></Structure></Structure></Array>
        """;

    private static readonly DateTime Connected = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);

    private static readonly CosemObjectRow Register = new(3, "1-0:2.8.0.255", 0);

    private static readonly string ConnectionString = Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database")!;

    private readonly ObjectListStore store = new(ConnectionString);

    [Fact]
    public async Task Stored_equals_fresh_after_each_write()
    {
        Guid list = await FirmwareListAsync([]);
        await AssertFreshAsync(Owner.Firmware, list, "empty list");

        await AddFirmwareObjectsAsync(list, [ObjectListCases.Clock, ObjectListCases.Energy, Register]);
        await AssertFreshAsync(Owner.Firmware, list, "after insert");

        await ExecuteAsync(
            "UPDATE dc.firmware_cosem_object SET version = 1 WHERE firmware_version_id = @list AND class_id = 3 AND obis = '1-0:1.8.0.255';",
            new { list });
        await AssertFreshAsync(Owner.Firmware, list, "after a version change");

        await ExecuteAsync("DELETE FROM dc.firmware_cosem_object WHERE firmware_version_id = @list AND class_id = 8;", new { list });
        await AssertFreshAsync(Owner.Firmware, list, "after one delete");

        await ExecuteAsync("DELETE FROM dc.firmware_cosem_object WHERE firmware_version_id = @list;", new { list });
        await AssertFreshAsync(Owner.Firmware, list, "after clear");
        Assert.Equal(await EmptyAsync(), await StoredAsync(Owner.Firmware, list));
    }

    [Fact]
    public async Task Discover_replace_keeps_fingerprint()
    {
        var profile = Guid.CreateVersion7();

        Assert.True(await store.StoreAsync(profile, TwoObjects, Connected, Connected.AddMinutes(1), CancellationToken.None));
        await AssertFreshAsync(Owner.Device, profile, "after a read of two objects");
        Assert.NotEqual(await EmptyAsync(), await StoredAsync(Owner.Device, profile));

        Assert.True(await store.StoreAsync(profile, "<Array Qty=\"00\" />", Connected, Connected.AddMinutes(2), CancellationToken.None));
        await AssertFreshAsync(Owner.Device, profile, "after a read of no objects");
        Assert.Equal(await EmptyAsync(), await StoredAsync(Owner.Device, profile));
    }

    [Fact]
    public async Task Empty_list_and_empty_read_match()
    {
        Guid list = await FirmwareListAsync([]);
        Guid profile = await DeviceReadAsync([]);

        Assert.Equal(await StoredAsync(Owner.Firmware, list), await StoredAsync(Owner.Device, profile));
    }

    [Fact]
    public async Task Access_modes_do_not_change_it()
    {
        Guid plain = await DeviceReadAsync([ObjectListCases.Clock]);
        Guid withModes = await DeviceReadAsync([ObjectListCases.Clock], attributes: """[{"index":2,"mode":3}]""");

        Assert.Equal(await StoredAsync(Owner.Device, plain), await StoredAsync(Owner.Device, withModes));
    }

    [Fact]
    public async Task Version_change_changes_it()
    {
        Guid list = await FirmwareListAsync([ObjectListCases.Clock, ObjectListCases.Energy]);
        Guid profile = await DeviceReadAsync([ObjectListCases.Clock, ObjectListCases.Energy]);
        Assert.Equal(await StoredAsync(Owner.Firmware, list), await StoredAsync(Owner.Device, profile));

        await ExecuteAsync("UPDATE dc.cosem_object SET version = 1 WHERE device_profile_id = @profile AND class_id = 8;", new { profile });

        Assert.NotEqual(await StoredAsync(Owner.Firmware, list), await StoredAsync(Owner.Device, profile));
    }

    [Fact]
    public async Task Plain_update_is_tracked()
    {
        Guid profile = await DeviceReadAsync([ObjectListCases.Clock]);
        Guid before = await StoredAsync(Owner.Device, profile);

        await ExecuteAsync("UPDATE dc.cosem_object SET obis = '0-0:1.0.1.255' WHERE device_profile_id = @profile;", new { profile });

        await AssertFreshAsync(Owner.Device, profile, "after a hand update");
        Assert.NotEqual(before, await StoredAsync(Owner.Device, profile));
    }

    [Fact]
    public async Task Delete_list_succeeds()
    {
        Guid list = await FirmwareListAsync([ObjectListCases.Clock, ObjectListCases.Energy]);

        await ExecuteAsync("DELETE FROM dc.firmware_object_list WHERE firmware_version_id = @list;", new { list });

        Assert.Equal(0, await ScalarAsync<int>("SELECT count(*)::int FROM dc.firmware_object_list WHERE firmware_version_id = @list;", new { list }));
        Assert.Equal(0, await ScalarAsync<int>("SELECT count(*)::int FROM dc.firmware_cosem_object WHERE firmware_version_id = @list;", new { list }));
    }

    [Fact]
    public async Task Failure_only_record_inserts()
    {
        var profile = Guid.CreateVersion7();

        await store.RecordFailureAsync(profile, "1.2.3", Connected, CancellationToken.None);

        Assert.Equal(await EmptyAsync(), await StoredAsync(Owner.Device, profile));
    }

    [Fact]
    public async Task Order_does_not_matter()
    {
        Guid first = await DeviceReadAsync([ObjectListCases.Clock, ObjectListCases.Energy, Register]);
        Guid second = await DeviceReadAsync([Register, ObjectListCases.Energy, ObjectListCases.Clock]);
        Guid list = await FirmwareListAsync([ObjectListCases.Energy, Register, ObjectListCases.Clock]);

        Assert.Equal(await StoredAsync(Owner.Device, first), await StoredAsync(Owner.Device, second));
        Assert.Equal(await StoredAsync(Owner.Device, first), await StoredAsync(Owner.Firmware, list));
    }

    [Fact]
    public async Task Every_stored_row_is_fresh()
    {
        await FirmwareListAsync([ObjectListCases.Clock]);
        await DeviceReadAsync([ObjectListCases.Energy]);

        int stale = await ScalarAsync<int>(
            """
            SELECT
              (SELECT count(*) FROM dc.firmware_object_list l
               WHERE l.objects_fingerprint IS DISTINCT FROM (
                   SELECT dc.object_list_fingerprint(array_agg(o.class_id::integer), array_agg(o.obis::text), array_agg(o.version::integer))
                   FROM dc.firmware_cosem_object o WHERE o.firmware_version_id = l.firmware_version_id))
            + (SELECT count(*) FROM dc.device_object_list_read r
               WHERE r.objects_fingerprint IS DISTINCT FROM (
                   SELECT dc.object_list_fingerprint(array_agg(o.class_id::integer), array_agg(o.obis::text), array_agg(o.version::integer))
                   FROM dc.cosem_object o WHERE o.device_profile_id = r.device_profile_id))
            """,
            new { });

        Assert.Equal(0, stale);
    }

    // Two transactions add objects to one read record. The second waits on the record's row lock; once the first commits it
    // must hash both writes, not the snapshot it started with.
    [Fact]
    public async Task Concurrent_writes_to_one_owner_end_fresh()
    {
        Guid profile = await DeviceReadAsync([ObjectListCases.Clock]);

        await RaceAsync(
            first: "INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc) VALUES (@profile, 3, 0, '1-0:1.8.0.255', '[]', '[]', now());",
            second: "INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc) VALUES (@profile, 3, 0, '1-0:2.8.0.255', '[]', '[]', now());",
            profile);

        await AssertFreshAsync(Owner.Device, profile, "after two concurrent writes");
    }

    // Two first reads of one profile, as two Connector instances would write them: objects, then the record upsert. The
    // loser's upsert meets the winner's record; it must leave the fingerprint of all the rows, not the winner's alone.
    [Fact]
    public async Task Concurrent_first_reads_end_fresh()
    {
        var profile = Guid.CreateVersion7();
        const string Upsert =
            """
            INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count) VALUES (@profile, now(), 1)
            ON CONFLICT (device_profile_id) DO UPDATE SET read_at_utc = EXCLUDED.read_at_utc, object_count = EXCLUDED.object_count;
            """;

        await RaceAsync(
            first: "INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc) VALUES (@profile, 8, 0, '0-0:1.0.0.255', '[]', '[]', now());" + Upsert,
            second: "INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc) VALUES (@profile, 3, 0, '1-0:1.8.0.255', '[]', '[]', now());" + Upsert,
            profile);

        await AssertFreshAsync(Owner.Device, profile, "after two concurrent first reads");
    }

    /// <summary>
    /// Runs <paramref name="first"/> in an open transaction, then <paramref name="second"/> in another, which must block on the
    /// first; commits the first, lets the second finish, and commits it.
    /// </summary>
    private static async Task RaceAsync(string first, string second, Guid profile)
    {
        await using var a = new Npgsql.NpgsqlConnection(ConnectionString);
        await a.OpenAsync();
        await using Npgsql.NpgsqlTransaction ta = await a.BeginTransactionAsync();
        await a.ExecuteAsync(first, new { profile }, ta);

        Task blocked = WriteAndCommitAsync(second, profile);
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        bool waited = !blocked.IsCompleted;

        await ta.CommitAsync();
        await blocked;
        Assert.True(waited, "The second write should wait on the first one's lock.");
    }

    private static async Task WriteAndCommitAsync(string sql, Guid profile)
    {
        await using var connection = new Npgsql.NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using Npgsql.NpgsqlTransaction transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync(sql, new { profile }, transaction);
        await transaction.CommitAsync();
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------

    private enum Owner
    {
        Firmware,
        Device,
    }

    private async Task AssertFreshAsync(Owner owner, Guid id, string because)
    {
        Guid stored = await StoredAsync(owner, id);
        Guid fresh = await FreshAsync(owner, id);
        Assert.True(stored == fresh, $"{owner} {because}: stored {stored}, fresh {fresh}.");
    }

    private Task<Guid> StoredAsync(Owner owner, Guid id) => ScalarAsync<Guid>(
        owner == Owner.Firmware
            ? "SELECT objects_fingerprint FROM dc.firmware_object_list WHERE firmware_version_id = @id;"
            : "SELECT objects_fingerprint FROM dc.device_object_list_read WHERE device_profile_id = @id;",
        new { id });

    private Task<Guid> FreshAsync(Owner owner, Guid id) => ScalarAsync<Guid>(
        owner == Owner.Firmware
            ? """
              SELECT dc.object_list_fingerprint(array_agg(class_id::integer), array_agg(obis::text), array_agg(version::integer))
              FROM dc.firmware_cosem_object WHERE firmware_version_id = @id;
              """
            : """
              SELECT dc.object_list_fingerprint(array_agg(class_id::integer), array_agg(obis::text), array_agg(version::integer))
              FROM dc.cosem_object WHERE device_profile_id = @id;
              """,
        new { id });

    private Task<Guid> EmptyAsync() => ScalarAsync<Guid>("SELECT md5('')::uuid;", new { });

    /// <summary>A firmware object list of its own, written as EF writes it: the list row first, then its objects.</summary>
    private async Task<Guid> FirmwareListAsync(CosemObjectRow[] rows)
    {
        var list = Guid.CreateVersion7();
        await ExecuteAsync(
            """
            INSERT INTO dc.firmware_object_list (firmware_version_id, source, created_at_utc, created_by, row_version)
            VALUES (@list, 'Manual', now(), gen_random_uuid(), gen_random_uuid());
            """,
            new { list });
        await AddFirmwareObjectsAsync(list, rows);

        return list;
    }

    private async Task AddFirmwareObjectsAsync(Guid list, CosemObjectRow[] rows)
    {
        foreach (CosemObjectRow row in rows)
        {
            await ExecuteAsync(
                """
                INSERT INTO dc.firmware_cosem_object (firmware_version_id, class_id, obis, version, created_at_utc, created_by)
                VALUES (@list, @classId, @obis, @version, now(), gen_random_uuid());
                """,
                new { list, classId = (int)row.ClassId, obis = row.Obis, version = (short)row.Version });
        }
    }

    /// <summary>A meter's read of its own, written as the state tests write it: the record first, then the objects.</summary>
    private async Task<Guid> DeviceReadAsync(CosemObjectRow[] rows, string attributes = "[]")
    {
        var profile = Guid.CreateVersion7();
        await ExecuteAsync(
            "INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count) VALUES (@profile, now(), @count);",
            new { profile, count = rows.Length });

        foreach (CosemObjectRow row in rows)
        {
            await ExecuteAsync(
                """
                INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
                VALUES (@profile, @classId, @version, @obis, @attributes::jsonb, '[]'::jsonb, now());
                """,
                new { profile, classId = (int)row.ClassId, version = (short)row.Version, obis = row.Obis, attributes });
        }

        return profile;
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return (await connection.ExecuteScalarAsync<T>(sql, parameters))!;
    }
}
