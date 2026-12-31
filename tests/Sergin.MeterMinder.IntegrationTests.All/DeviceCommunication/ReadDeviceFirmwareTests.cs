using Dapper;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ReadFirmware;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.IntegrationTests.All.Tasks;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// Read now: the firmware Get goes through the COSEM request path (the Connector here played by <see cref="FakeConnectorWorker"/>),
/// the answer is recorded on the profile, and Hosts.All's relay carries it to DeviceManagement. An unchanged text moves the read
/// time on the Connector's profile and publishes nothing, as the listener's read does.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ReadDeviceFirmwareTests(SerginWebApiFactory<Program> factory)
{
    private const string Event = "dc.device.firmware-reported.v1";

    // "1.0.0" padded with two NULs and a space, as a meter's fixed-width object may answer it.
    private const string PaddedOneZeroZero = "<OctetString Value=\"312E302E30000020\" />";

    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Read_now_sends_the_standards_firmware_get_and_records_the_normalized_text()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Answering(profile, _ => PaddedOneZeroZero);

        Ended ended = await RunAsync(profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Request request = await RequestAsync(profile);
        Assert.Equal("get", request.Operation);
        Assert.Equal(1, request.ClassId);
        Assert.Equal("1-0:0.2.0.255", request.Obis);
        Assert.Equal(2, request.Index);
        Assert.Null(request.CatalogEntry);

        (string? firmware, DateTime? at) = await ReportedAsync(profile);
        Assert.Equal("1.0.0", firmware);
        Assert.NotNull(at);
    }

    [Fact]
    public async Task Read_now_reaches_DeviceManagement_through_the_hosts_relay()
    {
        (Guid profile, Guid device) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Answering(profile, _ => PaddedOneZeroZero);

        await RunAsync(profile);

        DeviceQueryResponse reported = await WaitForDeviceManagementAsync(device, response => response.ReportedFirmware is not null);
        Assert.Equal("1.0.0", reported.ReportedFirmware);
        Assert.Equal(1, await PublishedAsync(device));
    }

    [Fact]
    public async Task Read_now_updates_read_time_even_when_unchanged_and_publishes_once()
    {
        (Guid profile, Guid device) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Answering(profile, _ => PaddedOneZeroZero);

        await RunAsync(profile);
        (_, DateTime? first) = await ReportedAsync(profile);
        await Task.Delay(TimeSpan.FromMilliseconds(50));
        await RunAsync(profile);
        (string? firmware, DateTime? second) = await ReportedAsync(profile);

        Assert.Equal("1.0.0", firmware);
        Assert.True(second > first, $"The read time did not move: {first:O} then {second:O}.");
        Assert.Equal(1, await PublishedAsync(device));
    }

    [Fact]
    public async Task Read_now_with_another_text_publishes_again()
    {
        (Guid profile, Guid device) = await ReadyProfileAsync();
        await using (var first = FakeConnectorWorker.Answering(profile, _ => PaddedOneZeroZero))
        {
            await RunAsync(profile);
        }

        await using var second = FakeConnectorWorker.Answering(profile, _ => "<String Value=\"1.1.0\" />");
        await RunAsync(profile);

        Assert.Equal("1.1.0", (await ReportedAsync(profile)).Firmware);
        Assert.Equal(2, await PublishedAsync(device));
    }

    [Fact]
    public async Task Read_now_on_disconnected_meter_fails_with_not_connected()
    {
        (Guid profile, Guid device) = await ReadyProfileAsync();

        Ended ended = await RunAsync(profile);

        Assert.Equal("Failed", ended.ItemStatus);
        Assert.Equal(CosemErrorCodes.NotConnected, ended.ErrorCode);
        Assert.Equal((null, null), await ReportedAsync(profile));
        Assert.Equal(0, await PublishedAsync(device));
    }

    [Fact]
    public async Task A_meter_that_refuses_the_object_stores_nothing()
    {
        (Guid profile, Guid device) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Refusing(profile, "UndefinedObject");

        Ended ended = await RunAsync(profile);

        Assert.Equal("Failed", ended.ItemStatus);
        Assert.Equal(CosemErrorCodes.DeviceAnswered, ended.ErrorCode);
        Assert.Equal((null, null), await ReportedAsync(profile));
        Assert.Equal(0, await PublishedAsync(device));
    }

    [Fact]
    public async Task An_answer_that_is_not_a_text_fails_and_stores_nothing()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Answering(profile, _ => "<UInt32 Value=\"00000005\" />");

        Ended ended = await RunAsync(profile);

        Assert.Equal("Failed", ended.ItemStatus);
        Assert.Equal(CosemErrorCodes.RequestFailed, ended.ErrorCode);
        Assert.Equal((null, null), await ReportedAsync(profile));
    }

    // The meter is connected during the wait, so the listener's own saves and DeviceManagement's events write the same row. The
    // save then conflicts, the engine runs the item again with a fresh load, and the read is stored all the same.
    [Fact]
    public async Task Read_now_survives_a_write_to_the_profile_during_the_wait()
    {
        (Guid profile, Guid device) = await ReadyProfileAsync();
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(
            builder => builder.UseSetting("Sergin:Tasks:RetryIntervalsSeconds:0", "1"));
        using var answers = new SemaphoreSlim(0);
        await using var connector = FakeConnectorWorker.Gated(profile, answers, _ => PaddedOneZeroZero);

        TaskRunRef run;
        using (IServiceScope circuit = host.Services.CreateScope())
        {
            ErrorOr<TaskRunStartedResponse> started = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
                .StartTaskAsync(new ReadDeviceFirmwareCommand(Target), [new TaskTarget(profile)]);
            Assert.False(started.IsError, started.IsError ? started.FirstError.Description : string.Empty);
            run = started.Value.Run;
        }

        // The request row exists once the handler has loaded the profile; the Connector answers only after the write.
        await using (NpgsqlConnection connection = await OpenAsync())
        {
            DateTime deadline = DateTime.UtcNow + RunTimeout;
            while (await connection.ExecuteScalarAsync<int>("SELECT count(*)::int FROM dc.cosem_request WHERE device_profile_id = @profile;", new { profile }) == 0)
            {
                Assert.True(DateTime.UtcNow < deadline, "The run wrote no request row.");
                await Task.Delay(TimeSpan.FromMilliseconds(50));
            }

            await connection.ExecuteAsync("UPDATE dc.device_profile SET row_version = gen_random_uuid() WHERE id = @profile;", new { profile });
        }

        answers.Release();

        await TaskRunReader.WaitAsync(host.Services, run, RunTimeout);

        await using NpgsqlConnection read = await OpenAsync();
        (string status, int attempts) = await read.QuerySingleAsync<(string, int)>(
            "SELECT status, attempts FROM dc.task_run_items WHERE run_id = @RunId;", new { run.RunId });
        Assert.Equal("Succeeded", status);
        Assert.Equal(2, attempts);
        Assert.Equal("1.0.0", (await ReportedAsync(profile)).Firmware);
        Assert.Equal(1, await PublishedAsync(device));
    }

    // A profile in a scope the caller cannot reach reads as one that does not exist, like every COSEM command.
    [Fact]
    public async Task Read_now_is_refused_for_a_profile_that_does_not_exist()
    {
        using IServiceScope circuit = factory.Services.CreateScope();

        ErrorOr<TaskRunStartedResponse> started = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .StartTaskAsync(new ReadDeviceFirmwareCommand(Target), [new TaskTarget(Guid.CreateVersion7())]);

        Assert.True(started.IsError);
    }

    private static DeviceProfileId Target => new(Guid.Empty);

    private Task<(Guid Profile, Guid Device)> ReadyProfileAsync() => new CosemCommandValidationTests(factory).ReadyProfileAsync();

    private async Task<Ended> RunAsync(Guid profile)
    {
        TaskRunRef run;
        using (IServiceScope circuit = factory.Services.CreateScope())
        {
            ErrorOr<TaskRunStartedResponse> started = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
                .StartTaskAsync(new ReadDeviceFirmwareCommand(Target), [new TaskTarget(profile)]);
            Assert.False(started.IsError, started.IsError ? started.FirstError.Description : string.Empty);
            run = started.Value.Run;
        }

        await TaskRunReader.WaitAsync(factory.Services, run, RunTimeout);

        await using NpgsqlConnection connection = await OpenAsync();
        return await connection.QuerySingleAsync<Ended>(
            "SELECT status AS ItemStatus, error_code AS ErrorCode FROM dc.task_run_items WHERE run_id = @RunId;",
            new { run.RunId });
    }

    private static async Task<Request> RequestAsync(Guid profile)
    {
        await using NpgsqlConnection connection = await OpenAsync();
        return await connection.QuerySingleAsync<Request>(
            """
            SELECT operation AS Operation, class_id AS ClassId, obis AS Obis, "index" AS Index, catalog_entry AS CatalogEntry
            FROM dc.cosem_request WHERE device_profile_id = @Profile;
            """,
            new { Profile = profile });
    }

    private static async Task<(string? Firmware, DateTime? AtUtc)> ReportedAsync(Guid profile)
    {
        await using NpgsqlConnection connection = await OpenAsync();
        return await connection.QuerySingleAsync<(string?, DateTime?)>(
            "SELECT reported_firmware, reported_firmware_at_utc FROM dc.device_profile WHERE id = @Profile;",
            new { Profile = profile });
    }

    // The outbox rows for this device: the event carries DM's device id, so the text finds them.
    private static async Task<int> PublishedAsync(Guid device)
    {
        await using NpgsqlConnection connection = await OpenAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM dc.outbox_messages WHERE type = @Event AND content::text LIKE '%' || @Device || '%';",
            new { Event, Device = device.ToString() });
    }

    private async Task<DeviceQueryResponse> WaitForDeviceManagementAsync(Guid device, Func<DeviceQueryResponse, bool> done)
    {
        DateTime deadline = DateTime.UtcNow + RunTimeout;
        while (true)
        {
            using IServiceScope scope = factory.Services.CreateScope();
            ErrorOr<DeviceQueryResponse> found = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
                .SendAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(device)));
            if (!found.IsError && done(found.Value))
            {
                return found.Value;
            }

            Assert.True(DateTime.UtcNow < deadline, "DeviceManagement did not show the reported firmware in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"));
        await connection.OpenAsync();
        return connection;
    }

    private sealed record Ended(string ItemStatus, string? ErrorCode);

    private sealed record Request(string Operation, int ClassId, string Obis, int Index, string? CatalogEntry);
}
