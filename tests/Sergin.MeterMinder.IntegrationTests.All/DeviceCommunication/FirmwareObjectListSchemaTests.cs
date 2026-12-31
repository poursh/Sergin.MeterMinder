using System.Data.Common;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The firmware object lists' tables: the migration's backfill of the read records, and a list saved and replaced through EF.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class FirmwareObjectListSchemaTests(SerginWebApiFactory<Program> factory)
{
    private static readonly DateTime t0 = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

    private static readonly PromotedFrom source = new(new DeviceProfileId(Guid.CreateVersion7()), "device-1", t0);

    // In a transaction that is rolled back: the backfill reads every profile's rows, other tests' included.
    [Fact]
    public async Task Backfill_adds_a_read_record_with_null_firmware()
    {
        var profile = Guid.CreateVersion7();
        var recorded = Guid.CreateVersion7();
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        using DbTransaction transaction = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync(
            """
            INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
            VALUES (@profile, 8, 0, '0-0:1.0.0.255', '[]', '[]', @at), (@profile, 3, 0, '1-0:1.8.0.255', '[]', '[]', @at),
                   (@recorded, 8, 0, '0-0:1.0.0.255', '[]', '[]', @at);
            INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count, firmware) VALUES (@recorded, @at, 7, '1.0.0');
            """,
            new { profile, recorded, at = t0 },
            transaction);

        await connection.ExecuteAsync(AddFirmwareObjectLists.BackfillReadRecords, transaction: transaction);

        const string read = "SELECT read_at_utc AS readAtUtc, object_count AS objectCount, firmware FROM dc.device_object_list_read WHERE device_profile_id = @id;";
        ReadRecord added = await connection.QuerySingleAsync<ReadRecord>(read, new { id = profile }, transaction);
        ReadRecord kept = await connection.QuerySingleAsync<ReadRecord>(read, new { id = recorded }, transaction);
        Assert.Equal(new ReadRecord(t0, 2, null), added);
        Assert.Equal(new ReadRecord(t0, 7, "1.0.0"), kept);
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task Replace_changes_the_stored_rows_and_the_row_version()
    {
        var id = new FirmwareVersionReference(Guid.CreateVersion7());
        CosemObjectRow moved = ObjectListCases.Energy with { Version = 1 };
        CosemObjectRow added = new(1, "0-0:96.1.0.255", 0);
        CosemObjectRow kept = new(15, "0-0:40.0.0.255", 1);
        await SaveAsync(lists => lists.Insert(FirmwareObjectList.Promote(id, source, [ObjectListCases.Clock, ObjectListCases.Energy, kept])));
        Guid before = await RowVersionAsync(id);

        await ChangeAsync(id, list => list.ReplaceWith(source, [added, moved, kept]));

        Guid after = await RowVersionAsync(id);
        Assert.NotEqual(before, after);
        await ChangeAsync(id, list =>
        {
            Assert.Equal([added, moved, kept], RowsOf(list));
            Assert.Equal(FirmwareObjectListSource.Promoted, list.Source);
            Assert.Equal(source, new PromotedFrom(list.PromotedFromProfileId!, list.PromotedFromDeviceText!, list.PromotedReadAtUtc!.Value));

            // A changed child row alone is a change to the list too.
            Assert.True(list.ChangeVersion(moved.ClassId, moved.Obis, 2));
        });
        Assert.NotEqual(after, await RowVersionAsync(id));

        await ChangeAsync(id, list =>
        {
            Assert.Equal([added, moved with { Version = 2 }, kept], RowsOf(list));
            list.Clear();
        });
        await ChangeAsync(id, list => Assert.Empty(list.Objects));
    }

    private static CosemObjectRow[] RowsOf(FirmwareObjectList list)
        => [.. list.Objects.Select(o => new CosemObjectRow(o.ClassId, o.Obis, o.Version)).OrderBy(row => row.ClassId)];

    private Task ChangeAsync(FirmwareVersionReference id, Action<FirmwareObjectList> change) => SaveAsync(async lists =>
        change(await lists.GetAsync(id) ?? throw new InvalidOperationException("The list is gone.")));

    private Task SaveAsync(Action<IFirmwareObjectListRepository> change) => SaveAsync(lists =>
    {
        change(lists);

        return Task.CompletedTask;
    });

    private async Task SaveAsync(Func<IFirmwareObjectListRepository, Task> change)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        await change(scope.ServiceProvider.GetRequiredService<IFirmwareObjectListRepository>());
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private async Task<Guid> RowVersionAsync(FirmwareVersionReference id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await connection.QuerySingleAsync<Guid>(
            "SELECT row_version FROM dc.firmware_object_list WHERE firmware_version_id = @id;", new { id = id.Value });
    }

    private sealed record ReadRecord(DateTime ReadAtUtc, int ObjectCount, string? Firmware);
}
