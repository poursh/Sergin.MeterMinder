using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// <see cref="ObjectListStore"/>: what one answer leaves in <c>dc.cosem_object</c> and <c>dc.device_object_list_read</c>, the
/// firmware stamp, the failure record and when an automatic read is due. Every test works on a device profile of its own.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ObjectListStoreTests(SerginWebApiFactory<Program> factory) : IAsyncDisposable
{
    private const string ReportedFirmware = "1.2.3";

    private const string TwoObjects = """
        <Array Qty="02"><Structure Qty="04"><UInt16 Value="0008" /><UInt8 Value="00" /><OctetString Value="0000010000FF" />
        <Structure Qty="02"><Array Qty="02"><Structure Qty="02"><Int8 Value="01" /><Enum Value="01" /></Structure>
        <Structure Qty="02"><Int8 Value="02" /><Enum Value="03" /></Structure></Array><Array Qty="01"><Structure Qty="02"><Int8 Value="01" /><Enum Value="01" /></Structure></Array></Structure></Structure>
        <Structure Qty="04"><UInt16 Value="0003" /><UInt8 Value="00" /><OctetString Value="0100010800FF" />
        <Structure Qty="02"><Array Qty="01"><Structure Qty="02"><Int8 Value="02" /><Enum Value="01" /></Structure></Array><Array Qty="00" /></Structure></Structure></Array>
        """;

    private const string OneObject = """
        <Array Qty="01"><Structure Qty="04"><UInt16 Value="0008" /><UInt8 Value="00" /><OctetString Value="0000010000FF" />
        <Structure Qty="02"><Array Qty="01"><Structure Qty="02"><Int8 Value="01" /><Enum Value="01" /></Structure></Array><Array Qty="00" /></Structure></Structure></Array>
        """;

    private static readonly DateTime Connected = new(2026, 12, 21, 10, 5, 0, DateTimeKind.Utc);

    private readonly DeviceProfileCommandTests commands = new(factory);
    private readonly ObjectListStore store = new(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database")!);
    private readonly CosemRequestQueue queue = new(
        Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database")!, CosemTestTimings.Limits.Unclaimed, NullLogger<CosemRequestQueue>.Instance);

    public async ValueTask DisposeAsync() => await queue.DisposeAsync();

    [Fact]
    public async Task Store_replaces_rows_and_writes_the_read_record()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        Assert.True(await store.StoreAsync(profile, OneObject, Connected, Connected.AddMinutes(2), CancellationToken.None));
        Assert.Equal(1, await CountAsync(profile));

        DateTime readAt = Connected.AddMinutes(3);
        Assert.True(await store.StoreAsync(profile, TwoObjects, Connected, readAt, CancellationToken.None));

        Assert.Equal(2, await CountAsync(profile));
        Assert.Equal(2, await QueryOneAsync<int>("SELECT count(*)::int FROM dc.cosem_object WHERE device_profile_id = @profile AND read_at_utc = @readAt;", new { profile, readAt }));
        ReadRecord record = await RecordAsync(profile);
        Assert.Equal(readAt, record.ReadAtUtc);
        Assert.Equal(2, record.ObjectCount);
        Assert.Equal(ReportedFirmware, record.Firmware);
        Assert.Null(record.FailedFirmware);
        Assert.Null(record.FailedAtUtc);
    }

    // The meter answered the firmware on this connection, so the list is the one of that firmware.
    [Fact]
    public async Task Firmware_read_on_this_connection_is_stamped()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, new DateTime(2026, 12, 21, 10, 5, 0, DateTimeKind.Utc));

        Assert.True(await store.StoreAsync(profile, OneObject, Connected, Connected.AddMinutes(1), CancellationToken.None));

        Assert.Equal(ReportedFirmware, (await RecordAsync(profile)).Firmware);
    }

    // Reported at 10:00, connected at 10:05: the meter may have been updated since, so the list is not stamped.
    [Fact]
    public async Task Firmware_read_before_this_connection_stamps_null()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc));

        Assert.True(await store.StoreAsync(profile, OneObject, Connected, Connected.AddMinutes(1), CancellationToken.None));

        ReadRecord record = await RecordAsync(profile);
        Assert.NotNull(record.ReadAtUtc);
        Assert.Null(record.Firmware);
    }

    [Fact]
    public async Task Store_never_touches_the_profiles_row_version()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        const string Version = "SELECT row_version::text FROM dc.device_profile WHERE id = @profile;";
        string? before = await QueryOneAsync<string>(Version, new { profile });

        await store.StoreAsync(profile, TwoObjects, Connected, Connected.AddMinutes(2), CancellationToken.None);
        await store.RecordFailureAsync(profile, ReportedFirmware, Connected.AddMinutes(3), CancellationToken.None);

        Assert.Equal(before, await QueryOneAsync<string>(Version, new { profile }));
    }

    [Fact]
    public async Task Malformed_answer_keeps_rows_and_record()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        await store.StoreAsync(profile, TwoObjects, Connected, Connected.AddMinutes(2), CancellationToken.None);
        ReadRecord before = await RecordAsync(profile);

        Assert.False(await store.StoreAsync(profile, "<OctetString Value=\"00\" />", Connected, Connected.AddMinutes(9), CancellationToken.None));

        Assert.Equal(2, await CountAsync(profile));
        Assert.Equal(before, await RecordAsync(profile));
    }

    [Fact]
    public async Task Empty_list_is_a_successful_read()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        await store.StoreAsync(profile, TwoObjects, Connected, Connected.AddMinutes(2), CancellationToken.None);
        DateTime readAt = Connected.AddMinutes(3);

        Assert.True(await store.StoreAsync(profile, "<Array Qty=\"00\" />", Connected, readAt, CancellationToken.None));

        Assert.Equal(0, await CountAsync(profile));
        ReadRecord record = await RecordAsync(profile);
        Assert.Equal(readAt, record.ReadAtUtc);
        Assert.Equal(0, record.ObjectCount);
    }

    [Fact]
    public async Task Failure_keeps_rows_and_last_good_read()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        DateTime readAt = Connected.AddMinutes(2);
        await store.StoreAsync(profile, TwoObjects, Connected, readAt, CancellationToken.None);
        DateTime failedAt = Connected.AddHours(25);

        await store.RecordFailureAsync(profile, "9.9.9", failedAt, CancellationToken.None);

        Assert.Equal(2, await CountAsync(profile));
        ReadRecord record = await RecordAsync(profile);
        Assert.Equal(readAt, record.ReadAtUtc);
        Assert.Equal(2, record.ObjectCount);
        Assert.Equal(ReportedFirmware, record.Firmware);
        Assert.Equal("9.9.9", record.FailedFirmware);
        Assert.Equal(failedAt, record.FailedAtUtc);
    }

    [Fact]
    public async Task Failure_without_an_earlier_read_leaves_no_read_time()
    {
        Guid profile = await ProfileAsync();

        await store.RecordFailureAsync(profile, ReportedFirmware, Connected, CancellationToken.None);

        ReadRecord record = await RecordAsync(profile);
        Assert.Null(record.ReadAtUtc);
        Assert.Null(record.ObjectCount);
        Assert.Equal(ReportedFirmware, record.FailedFirmware);
    }

    [Fact]
    public async Task Store_clears_an_earlier_failure()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        await store.RecordFailureAsync(profile, ReportedFirmware, Connected.AddMinutes(2), CancellationToken.None);

        await store.StoreAsync(profile, OneObject, Connected, Connected.AddMinutes(3), CancellationToken.None);

        ReadRecord record = await RecordAsync(profile);
        Assert.Null(record.FailedFirmware);
        Assert.Null(record.FailedAtUtc);
    }

    [Fact]
    public async Task Due_on_a_first_report()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));

        Assert.Equal(ReportedFirmware, await DueAsync(profile, Connected.AddMinutes(2)));
    }

    [Fact]
    public async Task Due_on_a_changed_report()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        await store.StoreAsync(profile, OneObject, Connected, Connected.AddMinutes(2), CancellationToken.None);
        DateTime later = Connected.AddDays(3);
        await ReportAsync(profile, "2.0.0", later.AddMinutes(1));

        Assert.Equal("2.0.0", await DueAsync(profile, later.AddMinutes(2), later));
    }

    // The backfill of the migration knew the rows but not the firmware they came from.
    [Fact]
    public async Task Due_for_a_backfilled_record_with_null_firmware()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        await ExecuteAsync(
            "INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count, firmware) VALUES (@profile, @at, 3, NULL);",
            new { profile, at = Connected.AddDays(-1) });

        Assert.Equal(ReportedFirmware, await DueAsync(profile, Connected.AddMinutes(2)));
    }

    [Fact]
    public async Task Not_due_for_the_same_firmware()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        await store.StoreAsync(profile, OneObject, Connected, Connected.AddMinutes(2), CancellationToken.None);

        Assert.Null(await DueAsync(profile, Connected.AddDays(30)));
    }

    [Fact]
    public async Task Not_due_with_no_reported_firmware()
    {
        Guid profile = await ProfileAsync();

        Assert.Null(await DueAsync(profile, Connected.AddMinutes(2)));
    }

    [Fact]
    public async Task Not_due_when_the_firmware_was_reported_before_this_connection()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(-5));

        Assert.Null(await DueAsync(profile, Connected.AddMinutes(2)));
    }

    [Fact]
    public async Task Not_due_23_hours_59_minutes_after_a_failure_under_the_same_firmware()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        DateTime failedAt = Connected.AddMinutes(2);
        await store.RecordFailureAsync(profile, ReportedFirmware, failedAt, CancellationToken.None);

        Assert.Null(await DueAsync(profile, failedAt + new TimeSpan(23, 59, 0)));
    }

    [Fact]
    public async Task Due_24_hours_after_a_failure()
    {
        Guid profile = await ProfileAsync();
        await ReportAsync(profile, ReportedFirmware, Connected.AddMinutes(1));
        DateTime failedAt = Connected.AddMinutes(2);
        await store.RecordFailureAsync(profile, ReportedFirmware, failedAt, CancellationToken.None);

        Assert.Equal(ReportedFirmware, await DueAsync(profile, failedAt.AddHours(24)));
    }

    [Fact]
    public async Task Due_at_once_when_the_firmware_changed_after_the_failure()
    {
        Guid profile = await ProfileAsync();
        await store.RecordFailureAsync(profile, ReportedFirmware, Connected, CancellationToken.None);
        await ReportAsync(profile, "2.0.0", Connected.AddMinutes(1));

        Assert.Equal("2.0.0", await DueAsync(profile, Connected.AddMinutes(2)));
    }

    // An attribute without selectors has no key for them, so what the meter did not say stays unsaid.
    [Fact]
    public async Task Stores_the_selectors_the_meter_listed()
    {
        const string buffer = """
            <Array Qty="01"><Structure Qty="04"><UInt16 Value="0007" /><UInt8 Value="01" /><OctetString Value="0100630100FF" />
            <Structure Qty="02"><Array Qty="02"><Structure Qty="03"><Int8 Value="01" /><Enum Value="01" /><None /></Structure>
            <Structure Qty="03"><Int8 Value="02" /><Enum Value="01" /><Array Qty="01"><Int8 Value="01" /></Array></Structure></Array><Array Qty="00" /></Structure></Structure></Array>
            """;
        Guid profile = await ProfileAsync();

        Assert.True(await store.StoreAsync(profile, buffer, Connected, Connected.AddMinutes(2), CancellationToken.None));

        Assert.True(await QueryOneAsync<bool>(
            """
            SELECT attribute_access = '[{"index":1,"mode":1},{"index":2,"mode":1,"selectors":[1]}]'::jsonb
            FROM dc.cosem_object WHERE device_profile_id = @profile;
            """,
            new { profile }));
    }

    // The operator's read (CompleteAsync) and the automatic one (StoreAsync) must leave the same rows and record.
    [Fact]
    public async Task Operator_and_automatic_paths_write_the_same()
    {
        Guid viaQueue = await ProfileAsync();
        Guid viaStore = await ProfileAsync();
        await ReportAsync(viaQueue, ReportedFirmware, Connected.AddMinutes(1));
        await ReportAsync(viaStore, ReportedFirmware, Connected.AddMinutes(1));

        string name = "Q" + Guid.CreateVersion7().ToString("N")[^15..];
        CosemRequest request = await QueueObjectListAsync(name, viaQueue);
        await queue.ClaimAsync([name], [], "test-claimer", 32, CancellationToken.None);
        Assert.True(await queue.CompleteAsync(request.Id, "test-claimer", true, null, TwoObjects, null, Connected, CancellationToken.None));
        Assert.True(await store.StoreAsync(viaStore, TwoObjects, Connected, Connected.AddMinutes(2), CancellationToken.None));

        Assert.Equal(await RowsAsync(viaQueue), await RowsAsync(viaStore));
        ReadRecord operatorRecord = await RecordAsync(viaQueue);
        ReadRecord automaticRecord = await RecordAsync(viaStore);
        Assert.Equal(automaticRecord with { ReadAtUtc = operatorRecord.ReadAtUtc }, operatorRecord);
        Assert.Equal(2, operatorRecord.ObjectCount);
        Assert.Equal(ReportedFirmware, operatorRecord.Firmware);
    }

    private sealed record ReadRecord(DateTime? ReadAtUtc, int? ObjectCount, string? Firmware, string? FailedFirmware, DateTime? FailedAtUtc);

    private Task<string?> DueAsync(Guid profile, DateTime now, DateTime? connectedAt = null) =>
        store.FindDueAsync(profile, connectedAt ?? Connected, now, CancellationToken.None);

    private async Task<Guid> ProfileAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (_, _, Guid model, _) = await DeviceProfileCommandTests.CreateNamedModelAsync(dispatcher);
        Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");

        return (await commands.WaitForLiveProfileAsync(device)).Id.Value;
    }

    private Task ReportAsync(Guid profile, string firmware, DateTime atUtc) => ExecuteAsync(
        "UPDATE dc.device_profile SET reported_firmware = @firmware, reported_firmware_at_utc = @atUtc WHERE id = @profile;",
        new { profile, firmware, atUtc });

    private Task<int> CountAsync(Guid profile) =>
        QueryOneAsync<int>("SELECT count(*)::int FROM dc.cosem_object WHERE device_profile_id = @profile;", new { profile });

    private async Task<ReadRecord> RecordAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await Dapper.SqlMapper.QuerySingleAsync<ReadRecord>(
            connection,
            """
            SELECT read_at_utc AS ReadAtUtc, object_count AS ObjectCount, firmware AS Firmware, failed_firmware AS FailedFirmware,
                   failed_at_utc AS FailedAtUtc
            FROM dc.device_object_list_read WHERE device_profile_id = @profile;
            """,
            new { profile });
    }

    private async Task<string[]> RowsAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return [.. await Dapper.SqlMapper.QueryAsync<string>(
            connection,
            """
            SELECT class_id || '|' || obis || '|' || version || '|' || attribute_access::text || '|' || method_access::text
            FROM dc.cosem_object WHERE device_profile_id = @profile ORDER BY obis, class_id;
            """,
            new { profile })];
    }

    private async Task<T?> QueryOneAsync<T>(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await Dapper.SqlMapper.QuerySingleOrDefaultAsync<T>(connection, sql, parameters);
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Dapper.SqlMapper.ExecuteAsync(connection, sql, parameters);
    }

    private async Task<CosemRequest> QueueObjectListAsync(string logicalDeviceName, Guid profile)
    {
        (_, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);
        var request = CosemRequest.Queue(
            new DeviceProfileId(profile), Guid.CreateVersion7(), logicalDeviceName, Guid.CreateVersion7(), itemId,
            CosemOperation.Get, 15, "0-0:40.0.0.255", 2, "clock.time.get", null, Guid.CreateVersion7(), DateTime.UtcNow, null, null);

        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<CosemRequest> queued = await scope.ServiceProvider.GetRequiredService<ICosemRequestStore>()
            .QueueAsync(request, CosemTestTimings.Limits, CancellationToken.None);
        Assert.False(queued.IsError);

        return queued.Value;
    }
}
