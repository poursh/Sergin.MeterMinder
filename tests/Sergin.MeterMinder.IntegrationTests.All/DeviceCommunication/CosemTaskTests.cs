using Dapper;
using ErrorOr;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.IntegrationTests.All.Tasks;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.Application.Times;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The three COSEM tasks queue one request row per run item and wait for the Connector, here played by
/// <see cref="FakeConnectorWorker"/>. The timings are the shortened ones IntegrationTests.All sets for the whole host
/// (<see cref="CosemTestTimings"/>): unclaimed 3 s, poll 1 s, claimed grace 3 s.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemTaskTests(SerginWebApiFactory<Program> factory)
{
    private const string ClockGet = "clock.time.get";
    private const string ClockSet = "clock.time.set";

    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Read_succeeds_when_connector_answers()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);

        Ended ended = await RunAsync(new ReadCosemObjectCommand(Target, ClockGet), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("succeeded", row.Status);
        Assert.Equal("get", row.Operation);
        Assert.Equal(ClockGet, row.CatalogEntry);
        Assert.Equal(ended.ItemId, row.TaskRunItemId);
    }

    [Fact]
    public async Task Read_attribute_queues_a_get_without_catalog_entry()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);

        Ended ended = await RunAsync(new ReadCosemAttributeCommand(Target, 8, "0-0:1.0.0.255", 3), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("succeeded", row.Status);
        Assert.Equal("get", row.Operation);
        Assert.Equal(8, row.ClassId);
        Assert.Equal(3, row.Index);
        Assert.Null(row.CatalogEntry);
    }

    [Fact]
    public async Task Read_buffer_by_entry_queues_get_with_selector()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);
        var sent = CosemSelection.ByEntry(95, 96);

        Ended ended = await RunAsync(new ReadCosemAttributeCommand(Target, 7, "1-0:99.1.0.255", 2, sent), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("get", row.Operation);
        Assert.Equal(7, row.ClassId);
        Assert.Equal(2, row.Index);
        Assert.Equal((short)CosemAccessSelection.Entry, row.AccessSelector);
        Assert.Equal(sent, CosemAccessSelection.Read((byte?)row.AccessSelector, row.AccessXml));
    }

    // A Local bound is the same instant in UTC, converted, never relabelled (on a machine at UTC the two agree).
    [Fact]
    public async Task Read_buffer_by_date_converts_a_local_bound_to_utc()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);
        var from = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Local);
        var to = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Local);

        Ended ended = await RunAsync(
            new ReadCosemAttributeCommand(Target, 7, "1-0:99.1.0.255", 2, CosemSelection.ByRange(from, to)), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal(CosemSelection.ByRange(from.ToUniversalTime(), to.ToUniversalTime()), CosemAccessSelection.Read((byte?)row.AccessSelector, row.AccessXml));
    }

    [Fact]
    public async Task History_item_carries_selection()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);
        var sent = CosemSelection.ByEntry(95, 96);
        await RunAsync(new ReadCosemAttributeCommand(Target, 7, "1-0:99.1.0.255", 2, sent), profile);
        using IServiceScope circuit = factory.Services.CreateScope();

        ErrorOr<CosemRequestsResponse> history = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAsync(new GetCosemRequestsQueryCommand(new DeviceProfileId(profile), null, 1));

        Assert.False(history.IsError, history.IsError ? history.FirstError.Description : null);
        Assert.Equal(sent, Assert.Single(history.Value.Items).Selection);
    }

    [Fact]
    public async Task Selection_on_clock_queues_nothing()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        using IServiceScope circuit = factory.Services.CreateScope();

        ErrorOr<TaskRunStartedResponse> started = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>().StartTaskAsync(
            new ReadCosemAttributeCommand(Target, 8, "0-0:1.0.0.255", 2, CosemSelection.ByEntry(1, 2)), [new TaskTarget(profile)]);

        Assert.True(started.IsError);
        Assert.Contains(started.Errors, error => error.Code == CosemErrorCodes.SelectionNotAllowed);
        Assert.Empty(await RowsAsync(profile));
    }

    [Fact]
    public async Task Read_object_list_queues_association_get()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);

        Ended ended = await RunAsync(new ReadCosemObjectListCommand(Target), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("get", row.Operation);
        Assert.Equal(15, row.ClassId);
        Assert.Equal("0-0:40.0.0.255", row.Obis);
        Assert.Equal(2, row.Index);
        Assert.Null(row.CatalogEntry);
    }

    // Review Focus 4: the meter's refusal is a final failure, never retried.
    [Fact]
    public async Task Device_error_fails_with_result_code()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Refusing(profile, "ReadWriteDenied");

        Ended ended = await RunAsync(new ReadCosemObjectCommand(Target, ClockGet), profile);

        Assert.Equal("Failed", ended.ItemStatus);
        Assert.Equal(CosemErrorCodes.DeviceAnswered, ended.ErrorCode);
        Assert.Equal(1, ended.Attempts);
        Assert.Contains("ReadWriteDenied", ended.ErrorDescription, StringComparison.Ordinal);
        Assert.Equal(1, connector.Claims);
    }

    [Fact]
    public async Task No_connector_expires_as_not_connected()
    {
        (Guid profile, _) = await ReadyProfileAsync();

        Ended ended = await RunAsync(new ReadCosemObjectCommand(Target, ClockGet), profile);

        Assert.Equal("Failed", ended.ItemStatus);
        Assert.Equal(CosemErrorCodes.NotConnected, ended.ErrorCode);
        Assert.Equal(1, ended.Attempts);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("expired", row.Status);
        Assert.Equal("The meter is not connected.", row.Error);
        Assert.Equal(row.Error, ended.ErrorDescription);
    }

    [Fact]
    public async Task No_connector_with_the_gateway_expires_as_gateway_not_connected()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await new DeviceProfileCommandTests(factory).ExecuteAsync(
            "UPDATE dc.device_profile SET gateway_device_id = @gateway, gateway_network_id = 0, gateway_physical_address = '\\x01'::bytea WHERE id = @profile;",
            ("gateway", Guid.CreateVersion7()), ("profile", profile));

        Ended ended = await RunAsync(new ReadCosemObjectCommand(Target, ClockGet), profile);

        Assert.Equal((CosemErrorCodes.GatewayNotConnected, 1), (ended.ErrorCode, ended.Attempts));
        Assert.Equal("The gateway of this meter is not connected.", ended.ErrorDescription);
        Assert.Equal("expired", Assert.Single(await RowsAsync(profile)).Status);
    }

    [Fact]
    public async Task Silent_connector_fails_as_ConnectorSilent()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await UseOneSecondResponseTimeoutAsync(profile);
        await using var connector = FakeConnectorWorker.Silent(profile);

        Ended ended = await RunAsync(new ReadCosemObjectCommand(Target, ClockGet), profile);

        Assert.Equal("Failed", ended.ItemStatus);
        Assert.Equal(CosemErrorCodes.ConnectorSilent, ended.ErrorCode);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("failed", row.Status);
        Assert.Equal("The Connector stopped answering.", row.Error);

        // Response timeout 1 s plus the grace of 3 s, counted from the claim, all on the database's clock.
        Assert.True(row.CompletedAtUtc - row.ClaimedAtUtc >= TimeSpan.FromSeconds(4), $"Failed after {row.CompletedAtUtc - row.ClaimedAtUtc}.");
    }

    // A claim the Connector wrote without a stamp is measured from when the task first sees it, not ignored forever.
    [Fact]
    public async Task Claim_without_stamp_is_measured_from_first_sight()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await UseOneSecondResponseTimeoutAsync(profile);
        await using var connector = FakeConnectorWorker.Silent(profile, stampClaim: false);

        Ended ended = await RunAsync(new ReadCosemObjectCommand(Target, ClockGet), profile);

        Assert.Equal("Failed", ended.ItemStatus);
        Assert.Equal(CosemErrorCodes.ConnectorSilent, ended.ErrorCode);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("failed", row.Status);
        Assert.NotNull(row.ClaimedAtUtc);
        Assert.True(row.CompletedAtUtc - row.ClaimedAtUtc >= TimeSpan.FromSeconds(4), $"Failed after {row.CompletedAtUtc - row.ClaimedAtUtc}.");
    }

    // The silence limit is measured on the database's clock only: a host whose clock runs an hour ahead still waits for
    // a Connector that answers after 1.5 s, instead of failing the request it is carrying out.
    [Fact]
    public async Task Host_clock_ahead_does_not_fail_a_claimed_request()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await UseOneSecondResponseTimeoutAsync(profile);
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IDateTimeProvider>(new AheadClock(TimeSpan.FromHours(1)));

            // Under an hour-ahead clock these would take other tests' runs for stale or old; the shared host runs them.
            foreach (ServiceDescriptor hosted in services
                .Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType?.Name is "TaskRunItemRecoveryService" or "TaskPurgeService" or "TaskTriggerRebuildService")
                .ToList())
            {
                services.Remove(hosted);
            }
        }));
        await using var connector = FakeConnectorWorker.Slow(profile, TimeSpan.FromSeconds(1.5));

        TaskRunRef run;
        using (IServiceScope circuit = host.Services.CreateScope())
        {
            ErrorOr<TaskRunStartedResponse> started = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
                .StartTaskAsync(new ReadCosemObjectCommand(Target, ClockGet), [new TaskTarget(profile)]);
            Assert.False(started.IsError, started.IsError ? started.FirstError.Description : string.Empty);
            run = started.Value.Run;
        }

        Ended ended = await WaitAsync(run);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Assert.Equal("succeeded", Assert.Single(await RowsAsync(profile)).Status);
    }

    [Fact]
    public async Task Cancel_while_pending_marks_cancelled()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        TaskRunRef run = await StartAsync(new ReadCosemObjectCommand(Target, ClockGet), profile);
        await WaitForRowAsync(profile);

        using (IServiceScope circuit = factory.Services.CreateScope())
        {
            ErrorOr<Success> cancelled = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
                .SendAsync(new CancelTaskRunCommand(run.Schema, run.RunId));
            Assert.False(cancelled.IsError, cancelled.IsError ? cancelled.FirstError.Description : string.Empty);
        }

        Ended ended = await WaitAsync(run);

        Assert.Equal("Cancelled", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("cancelled", row.Status);
    }

    // The first attempt queues and then throws; the retry finds the row (the validator and the store both take it over)
    // and waits for it: one row, one claim.
    [Fact]
    public async Task Retry_does_not_queue_again()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        var throwOnce = new ThrowOnce();
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Sergin:Tasks:RetryIntervalsSeconds:0", "1");
            builder.ConfigureTestServices(services =>
            {
                Type inner = services.Last(d => d.ServiceType == typeof(ICosemRequestStore)).ImplementationType!;
                services.AddTransient<ICosemRequestStore>(provider => new ThrowingAfterQueueStore(
                    (ICosemRequestStore)ActivatorUtilities.CreateInstance(provider, inner), throwOnce));
            });
        });
        await using var connector = FakeConnectorWorker.Succeeding(profile);

        TaskRunRef run;
        using (IServiceScope circuit = host.Services.CreateScope())
        {
            ErrorOr<TaskRunStartedResponse> started = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
                .StartTaskAsync(new ReadCosemObjectCommand(Target, ClockGet), [new TaskTarget(profile)]);
            Assert.False(started.IsError, started.IsError ? started.FirstError.Description : string.Empty);
            run = started.Value.Run;
        }

        Ended ended = await WaitAsync(run);

        Assert.True(throwOnce.Thrown);
        Assert.Equal("Succeeded", ended.ItemStatus);
        Assert.Equal(2, ended.Attempts);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("succeeded", row.Status);
        Assert.Equal(1, connector.Claims);
    }

    [Fact]
    public async Task Clock_value_is_stored_as_octet_string()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);
        var value = new CosemClockValue(new DateTime(2026, 12, 13, 14, 12, 3, DateTimeKind.Unspecified), -210);

        Ended ended = await RunAsync(new WriteCosemObjectCommand(Target, ClockSet, value), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("set", row.Operation);
        Assert.Equal("<OctetString Value=\"07EA0C0D070E0C0300FF2E00\" />", row.ValueXml);
    }

    // Not specified comes as a pair: deviation 8000 and clock status FF.
    [Fact]
    public async Task Clock_value_without_a_deviation_has_no_clock_status_either()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);
        var value = new CosemClockValue(new DateTime(2026, 12, 13, 14, 12, 3, DateTimeKind.Unspecified), null);

        await RunAsync(new WriteCosemObjectCommand(Target, ClockSet, value), profile);

        Assert.Equal("<OctetString Value=\"07EA0C0D070E0C03008000FF\" />", Assert.Single(await RowsAsync(profile)).ValueXml);
    }

    [Fact]
    public async Task Time_zone_set_stores_int16()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);

        Ended ended = await RunAsync(new WriteCosemObjectCommand(Target, "clock.time-zone.set", null, "-210"), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Assert.Equal("<Int16 Value=\"FF2E\" />", Assert.Single(await RowsAsync(profile)).ValueXml);
    }

    [Theory]
    [InlineData("goldcard.hes-port.set", "\"4059\"", "set", "0-0:96.50.24.255", 2, "<UInt16 Value=\"0FDB\" />")]
    [InlineData("goldcard.apn.set", "\"\"", "set", "0-0:96.50.25.255", 2, "<String Value=\"\" />")]
    [InlineData("goldcard.reboot", null, "action", "0-0:96.50.0.255", 139, "<None />")]
    public async Task A_shaped_write_queues_its_xml(string entry, string? value, string operation, string obis, int index, string xml)
    {
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);

        Ended ended = await RunAsync(new WriteCosemObjectCommand(Target, entry, null, value, number), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal((operation, 1, obis, index, xml), (row.Operation, row.ClassId, row.Obis, row.Index, row.ValueXml));
        Assert.Equal(entry, row.CatalogEntry);
    }

    [Fact]
    public async Task Hes_time_now_is_stored_as_its_marker()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);

        Ended ended = await RunAsync(new WriteCosemObjectCommand(Target, "clock.time.set-now", null), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Assert.Equal("hes-time-now", Assert.Single(await RowsAsync(profile)).ValueXml);
    }

    [Fact]
    public async Task Disconnect_action_sends_integer_zero()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);

        Ended ended = await RunAsync(new WriteCosemObjectCommand(Target, "disconnect.remote-disconnect", null), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("action", row.Operation);
        Assert.Equal(1, row.Index);
        Assert.Equal("<Int8 Value=\"00\" />", row.ValueXml);
    }

    [Fact]
    public async Task Free_form_request_is_stored_as_sent()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile);

        Ended ended = await RunAsync(
            new SendCosemRequestCommand(Target, CosemOperation.Set, 1, "0.0.96.1.0.255", 2, "<UInt8 Value=\"05\" />"), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("set", row.Operation);
        Assert.Equal(1, row.ClassId);
        Assert.Null(row.CatalogEntry);
        Assert.Equal("<UInt8 Value=\"05\" />", row.ValueXml);
    }

    // Review Focus 2: the Connector's answer arrives with no notification; the handler's poll finds it.
    [Fact]
    public async Task Lost_notification_is_caught_by_poll()
    {
        (Guid profile, _) = await ReadyProfileAsync();
        await using var connector = FakeConnectorWorker.Succeeding(profile, notify: false);

        Ended ended = await RunAsync(new ReadCosemObjectCommand(Target, ClockGet), profile);

        Assert.Equal("Succeeded", ended.ItemStatus);
        Row row = Assert.Single(await RowsAsync(profile));
        Assert.Equal("succeeded", row.Status);
        TimeSpan heardAfter = ended.CompletedAtUtc!.Value - row.CompletedAtUtc!.Value;
        Assert.True(heardAfter < TimeSpan.FromSeconds(2 * CosemTestTimings.PollSeconds), $"The answer was heard after {heardAfter}.");
    }

    /// <summary>The template's target id; the start replaces it with each target's.</summary>
    private static DeviceProfileId Target => new(Guid.Empty);

    private Task<(Guid Profile, Guid Device)> ReadyProfileAsync() => new CosemCommandValidationTests(factory).ReadyProfileAsync();

    private async Task<Ended> RunAsync(ITaskCommand template, Guid profile) => await WaitAsync(await StartAsync(template, profile));

    private async Task<TaskRunRef> StartAsync(ITaskCommand template, Guid profile)
    {
        using IServiceScope circuit = factory.Services.CreateScope();
        ErrorOr<TaskRunStartedResponse> started = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .StartTaskAsync(template, [new TaskTarget(profile)]);
        Assert.False(started.IsError, started.IsError ? started.FirstError.Description : string.Empty);

        return started.Value.Run;
    }

    private async Task<Ended> WaitAsync(TaskRunRef run)
    {
        await TaskRunReader.WaitAsync(factory.Services, run, RunTimeout);

        await using NpgsqlConnection connection = await OpenAsync();
        return await connection.QuerySingleAsync<Ended>(
            """
            SELECT id AS ItemId, status AS ItemStatus, error_code AS ErrorCode, error_description AS ErrorDescription,
                   attempts AS Attempts, completed_at_utc AS CompletedAtUtc
            FROM dc.task_run_items WHERE run_id = @RunId;
            """,
            new { run.RunId });
    }

    private static async Task<IReadOnlyList<Row>> RowsAsync(Guid profile)
    {
        await using NpgsqlConnection connection = await OpenAsync();
        return [.. await connection.QueryAsync<Row>(
            """
            SELECT id AS Id, task_run_item_id AS TaskRunItemId, operation AS Operation, class_id AS ClassId, obis AS Obis, "index" AS Index,
                   catalog_entry AS CatalogEntry, value_xml AS ValueXml, access_selector AS AccessSelector, access_xml AS AccessXml, status AS Status, error AS Error,
                   claimed_at_utc AS ClaimedAtUtc, completed_at_utc AS CompletedAtUtc
            FROM dc.cosem_request WHERE device_profile_id = @Profile;
            """,
            new { Profile = profile })];
    }

    private static async Task WaitForRowAsync(Guid profile)
    {
        DateTime deadline = DateTime.UtcNow + RunTimeout;
        while ((await RowsAsync(profile)).Count == 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "The run item wrote no request row.");
            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }
    }

    // A connection profile of its own with the shortest response timeout, so the claimed limit is 1 s + the grace.
    private async Task UseOneSecondResponseTimeoutAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<CreateConnectionProfileCommandResponse> created = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
                new ConnectionProfileName($"profile-{Guid.CreateVersion7()}"), new ClientSap(1), new ClientSystemTitle("SRG00001"),
                new SecurityPolicy(3), new TimeoutSeconds(TimeoutSeconds.Min), new MaxPduSize(1024), IsDefault: false));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        DeviceProfile tracked = (await profiles.GetAsync(new DeviceProfileId(profile)))!;
        tracked.UseConnectionProfile(new ConnectionProfileId(created.Value.Id));
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"));
        await connection.OpenAsync();
        return connection;
    }

    private sealed record Ended(
        Guid ItemId, string ItemStatus, string? ErrorCode, string? ErrorDescription, int Attempts, DateTime? CompletedAtUtc);

    private sealed record Row(
        Guid Id,
        Guid TaskRunItemId,
        string Operation,
        int ClassId,
        string Obis,
        int Index,
        string? CatalogEntry,
        string? ValueXml,
        short? AccessSelector,
        string? AccessXml,
        string Status,
        string? Error,
        DateTime? ClaimedAtUtc,
        DateTime? CompletedAtUtc);

    private sealed class AheadClock(TimeSpan ahead) : IDateTimeProvider
    {
        public DateTime UtcNow => DateTime.UtcNow + ahead;
    }

    private sealed class ThrowOnce
    {
        private int thrown;

        public bool Thrown => Volatile.Read(ref thrown) == 1;

        public bool TryTake() => Interlocked.Exchange(ref thrown, 1) == 0;
    }

    /// <summary>The real store, whose first <see cref="QueueAsync"/> in the host throws after the row is written.</summary>
    private sealed class ThrowingAfterQueueStore(ICosemRequestStore inner, ThrowOnce once) : ICosemRequestStore
    {
        public async Task<ErrorOr<CosemRequest>> QueueAsync(CosemRequest request, CosemLimits limits, CancellationToken cancellationToken)
        {
            ErrorOr<CosemRequest> queued = await inner.QueueAsync(request, limits, cancellationToken);

            return once.TryTake() ? throw new InvalidOperationException("The first attempt fails after queueing.") : queued;
        }

        public Task<CosemRequest?> FindByRunItemAsync(Guid runItemId, CancellationToken cancellationToken)
            => inner.FindByRunItemAsync(runItemId, cancellationToken);

        public Task<CosemRequest?> GetAsync(Guid id, CancellationToken cancellationToken) => inner.GetAsync(id, cancellationToken);

        public Task<bool> TryTransitionAsync(
            Guid id, CosemRequestStatus from, CosemRequestStatus to, string? error, CancellationToken cancellationToken)
            => inner.TryTransitionAsync(id, from, to, error, cancellationToken);

        public Task<bool> TryFailSilentAsync(Guid id, TimeSpan limit, string error, CancellationToken cancellationToken)
            => inner.TryFailSilentAsync(id, limit, error, cancellationToken);

        public Task<bool> TryExpireUnclaimedAsync(Guid id, TimeSpan limit, CancellationToken cancellationToken)
            => inner.TryExpireUnclaimedAsync(id, limit, cancellationToken);

        public Task<bool> AnyUnfinishedAsync(DeviceProfileId profile, CosemLimits limits, CancellationToken cancellationToken)
            => inner.AnyUnfinishedAsync(profile, limits, cancellationToken);
    }
}
