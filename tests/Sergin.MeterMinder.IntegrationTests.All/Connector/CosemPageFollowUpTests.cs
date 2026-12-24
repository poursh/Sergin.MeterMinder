using System.Data.Common;
using System.Globalization;
using Dapper;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Application.Tasks.Queries;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// What the COSEM page does after a send and how failures read (review fix round 1 of the page):
/// <list type="bullet">
/// <item>a run whose item ended without writing its request is found final through the run's items, and the card's text is
/// the item's code translated;</item>
/// <item>a stored failure, a meter refusal and an expiry read through their declared texts, never the stored English or the
/// raw result name;</item>
/// <item>the header's connection follows the latest evidence;</item>
/// <item>the requests query refuses a profile out of reach and never shows another device's request for a foreign run.</item>
/// </list>
/// The text checks use a localizer that answers every key with the key itself, so a text that went through its declaration
/// shows its key and a raw stored text shows as it was stored.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemPageFollowUpTests(SerginWebApiFactory<Program> factory)
{
    private static readonly IStringLocalizer keys = new KeyLocalizer();

    private static readonly int[] ScaledOrder = [3, 2];

    private static readonly int[] ClockAttributes = [1, 2, 3, 4, 5, 6, 7, 8, 9];

    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(60);

    private readonly CosemCommandValidationTests profiles = new(factory);

    [Fact]
    public async Task Run_item_failed_without_request_is_final_with_its_error_translated()
    {
        Guid runId = await InsertRunAsync("Failed", CosemErrorCodes.RequestInProgress, "This device already has a COSEM request in progress.");

        ErrorOr<IReadOnlyCollection<TaskRunItemListItem>> items = await SendAsync(new GetTaskRunItemsQuery("cn", runId));

        Assert.False(items.IsError, items.IsError ? items.FirstError.Description : null);
        TaskRunItemListItem finished = Assert.IsType<TaskRunItemListItem>(CosemRunItems.Finished(items.Value));
        Assert.Equal(
            DeviceProfileTexts.RequestInProgress.Detail.Key.Value,
            CosemRequestText.RunItemFailure(keys, finished.ErrorCode, finished.ErrorDescription));
    }

    [Fact]
    public void Run_item_still_running_is_not_final()
    {
        TaskRunItemListItem running = new(Guid.CreateVersion7(), TaskRunItemStatus.Running, 1, null, null, null, null);
        TaskRunItemListItem retrying = new(Guid.CreateVersion7(), TaskRunItemStatus.Retrying, 1, "Cosem.RequestInProgress", "x", null, null);

        Assert.Null(CosemRunItems.Finished([running]));
        Assert.Null(CosemRunItems.Finished([retrying]));
        Assert.Null(CosemRunItems.Finished([]));
    }

    [Fact]
    public void Run_item_failure_with_unknown_code_shows_its_description()
    {
        Assert.Equal("Device Management did not answer.", CosemRequestText.RunItemFailure(keys, "Id", "Device Management did not answer."));
    }

    [Fact]
    public void Expired_request_reads_as_not_connected()
    {
        CosemRequestItem expired = Item(CosemRequestStatus.Expired, error: DeviceProfileTexts.NotConnected.Detail.Default);

        Assert.Equal(DeviceProfileTexts.NotConnected.Detail.Key.Value, CosemRequestText.Failure(keys, expired));

        CosemRequestItem behindGateway = Item(CosemRequestStatus.Expired, error: DeviceProfileTexts.GatewayNotConnected.Detail.Default);
        Assert.Equal(DeviceProfileTexts.GatewayNotConnected.Detail.Key.Value, CosemRequestText.Failure(keys, behindGateway));
        Assert.Equal(
            DeviceProfileTexts.GatewayNotConnected.Detail.Key.Value,
            CosemRequestText.RunItemFailure(keys, CosemErrorCodes.GatewayNotConnected, "The gateway of this meter is not connected."));
    }

    [Fact]
    public void Stored_task_texts_read_as_their_declarations()
    {
        CosemRequestItem silent = Item(CosemRequestStatus.Failed, error: DeviceProfileTexts.ConnectorSilent.Detail.Default);
        CosemRequestItem dropped = Item(CosemRequestStatus.Failed, error: "The meter closed the connection.");

        Assert.Equal(DeviceProfileTexts.ConnectorSilent.Detail.Key.Value, CosemRequestText.Failure(keys, silent));
        Assert.Equal(DeviceProfileTexts.RequestFailed.Detail.Key.Value, CosemRequestText.Failure(keys, dropped));
        foreach (TextDefinition connectors in new[]
        {
            DeviceProfileTexts.GatewayLinkChanged, DeviceProfileTexts.MeterNotReady, DeviceProfileTexts.GatewayUnknown, DeviceProfileTexts.AnswerToEarlierRequest,
            DeviceProfileTexts.AnswerUnreadable, DeviceProfileTexts.MeterTimedOut, DeviceProfileTexts.RequestNotSent,
        })
        {
            Assert.Equal(connectors.Key.Value, CosemRequestText.Failure(keys, Item(CosemRequestStatus.Failed, error: connectors.Default)));
        }

        Assert.Null(CosemRequestText.Failure(keys, Item(CosemRequestStatus.Succeeded)));
    }

    [Fact]
    public void Meter_refusal_reads_through_the_result_texts()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IStringLocalizer english = scope.ServiceProvider.GetRequiredService<IStringLocalizer>();

        string? denied = CosemRequestText.Refusal(english, Item(CosemRequestStatus.Failed, resultCode: "ReadWriteDenied"));
        string? unknown = CosemRequestText.Refusal(english, Item(CosemRequestStatus.Failed, resultCode: "SomethingNew"));

        Assert.Equal("The meter refused: access denied.", denied);
        Assert.Equal("The meter refused: result SomethingNew.", unknown);
        Assert.Null(CosemRequestText.Refusal(english, Item(CosemRequestStatus.Succeeded)));
    }

    [Fact]
    public void Request_text_describes_range_in_ui_time_zone()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IStringLocalizer english = scope.ServiceProvider.GetRequiredService<IStringLocalizer>();
        CosemRequestItem item = Item(CosemRequestStatus.Succeeded) with
        {
            CatalogEntry = null,
            ClassId = 7,
            Obis = "1-0:99.1.0.255",
            Selection = CosemSelection.ByRange(new DateTime(2026, 12, 13, 20, 30, 0, DateTimeKind.Utc), new DateTime(2026, 12, 14, 20, 30, 0, DateTimeKind.Utc)),
        };

        ICultureFormatter formatter = scope.ServiceProvider.GetRequiredService<ICultureFormatter>();
        var tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");

        string label = CosemRequestText.Label(english, item, formatter, tehran);

        Assert.EndsWith("by date 14 Dec 2026 00:00 – 15 Dec 2026 00:00", label, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2026)]
    [InlineData(1970)]
    public void RequestHistory_FaCulture_ShowsPersianDates(int year)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("fa-IR");
        try
        {
            using IServiceScope scope = factory.Services.CreateScope();
            IStringLocalizer english = scope.ServiceProvider.GetRequiredService<IStringLocalizer>();
            ICultureFormatter formatter = scope.ServiceProvider.GetRequiredService<ICultureFormatter>();
            var from = new DateTime(year, 12, 13, 20, 30, 0, DateTimeKind.Utc);
            var to = new DateTime(year, 12, 14, 20, 30, 0, DateTimeKind.Utc);
            CosemRequestItem item = Item(CosemRequestStatus.Succeeded) with { CatalogEntry = null, Selection = CosemSelection.ByRange(from, to) };
            var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");

            string label = CosemRequestText.Label(english, item, formatter, zone);

            string expectedFrom = formatter.DateTime(new DateTimeOffset(from), zone);
            string expectedTo = formatter.DateTime(new DateTimeOffset(to), zone);
            Assert.EndsWith($"by date {expectedFrom} – {expectedTo}", label, StringComparison.Ordinal);
            Assert.DoesNotContain($"{year}-12-14", label, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Request_text_describes_rows()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IStringLocalizer english = scope.ServiceProvider.GetRequiredService<IStringLocalizer>();
        CosemRequestItem item = Item(CosemRequestStatus.Succeeded) with { Selection = CosemSelection.ByEntry(95, 96) };

        string label = CosemRequestText.Label(english, item, scope.ServiceProvider.GetRequiredService<ICultureFormatter>(), TimeZoneInfo.Utc);

        Assert.EndsWith("rows 95–96", label, StringComparison.Ordinal);
        Assert.Equal(CosemRequestText.Label(english, item with { Selection = null }, scope.ServiceProvider.GetRequiredService<ICultureFormatter>(), TimeZoneInfo.Utc) + " rows 95–96", label);
    }

    [Theory]
    [InlineData("HardwareFault")]
    [InlineData("TemporaryFailure")]
    [InlineData("ReadWriteDenied")]
    [InlineData("UndefinedObject")]
    [InlineData("InconsistentClass")]
    [InlineData("UnavailableObject")]
    [InlineData("UnmatchedType")]
    [InlineData("AccessViolated")]
    [InlineData("DataBlockUnavailable")]
    [InlineData("LongGetOrReadAborted")]
    [InlineData("NoLongGetOrReadInProgress")]
    [InlineData("LongSetOrWriteAborted")]
    [InlineData("NoLongSetOrWriteInProgress")]
    [InlineData("DataBlockNumberInvalid")]
    [InlineData("OtherReason")]
    public void Every_dlms_result_has_a_text(string resultCode)
    {
        Assert.NotNull(CosemUiTexts.ResultCodeText(resultCode));
    }

    [Fact]
    public void Connection_follows_the_latest_evidence()
    {
        DateTime now = new(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);

        Assert.Equal(CosemConnection.Unknown, CosemOnline.Derive(null, null, now));
        Assert.Equal(CosemConnection.Online, CosemOnline.Derive(now.AddMinutes(-5), null, now));
        Assert.Equal(CosemConnection.Unknown, CosemOnline.Derive(now.AddHours(-2), null, now));
        Assert.Equal(CosemConnection.Online, CosemOnline.Derive(null, Item(CosemRequestStatus.Succeeded, completed: now.AddMinutes(-1)), now));

        // A refusal is an answer; a failure without a result says nothing.
        Assert.Equal(CosemConnection.Online, CosemOnline.Derive(null, Item(CosemRequestStatus.Failed, resultCode: "ReadWriteDenied", completed: now.AddMinutes(-1)), now));
        Assert.Equal(CosemConnection.Unknown, CosemOnline.Derive(null, Item(CosemRequestStatus.Failed, error: "x", completed: now.AddMinutes(-1)), now));

        // An expiry after the last answer is Offline; a read after the expiry is Online again.
        Assert.Equal(CosemConnection.Offline, CosemOnline.Derive(now.AddMinutes(-10), Item(CosemRequestStatus.Expired, completed: now.AddMinutes(-1)), now));
        Assert.Equal(CosemConnection.Online, CosemOnline.Derive(now.AddMinutes(-1), Item(CosemRequestStatus.Expired, completed: now.AddMinutes(-10)), now));
    }

    [Fact]
    public async Task Requests_query_finds_latest_finished_request()
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        await InsertRequestAsync(profile, device, "expired", DateTime.UtcNow.AddMinutes(-2));
        await InsertRequestAsync(profile, device, "pending", DateTime.UtcNow.AddMinutes(-1));

        ErrorOr<CosemRequestsResponse> result = await SendAsync(new GetCosemRequestsQueryCommand(new DeviceProfileId(profile), null, 1));

        Assert.False(result.IsError);
        Assert.Equal(CosemRequestStatus.Pending, result.Value.Current?.Status);
        Assert.Equal(CosemRequestStatus.Expired, result.Value.LatestFinished?.Status);
    }

    [Fact]
    public async Task Requests_query_of_profile_out_of_reach_is_not_found()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid inReach, _) = await profiles.ReadyProfileAsync(tree.Feeder1);
        (Guid outOfReach, _) = await profiles.ReadyProfileAsync(tree.South);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        ErrorOr<CosemRequestsResponse> refused =
            await SendAsync(new GetCosemRequestsQueryCommand(new DeviceProfileId(outOfReach), null, 1), caller, tree.North);
        ErrorOr<CosemRequestsResponse> reached =
            await SendAsync(new GetCosemRequestsQueryCommand(new DeviceProfileId(inReach), null, 1), caller, tree.North);

        Assert.True(refused.IsError);
        Assert.Equal(ErrorType.NotFound, refused.FirstError.Type);
        Assert.False(reached.IsError, reached.IsError ? reached.FirstError.Description : null);
    }

    [Fact]
    public async Task Foreign_run_never_surfaces_another_device_request()
    {
        (Guid mine, _) = await profiles.ReadyProfileAsync();
        (Guid other, Guid otherDevice) = await profiles.ReadyProfileAsync();
        Guid foreignRun = await InsertRequestAsync(other, otherDevice, "succeeded", DateTime.UtcNow);

        ErrorOr<CosemRequestsResponse> result = await SendAsync(new GetCosemRequestsQueryCommand(new DeviceProfileId(mine), foreignRun, 1));

        Assert.False(result.IsError);
        Assert.Null(result.Value.Current);
        Assert.Empty(result.Value.Items);
    }

    [Fact]
    public async Task Spinner_follows_the_run_across_object_switch()
    {
        const string ClockGet = "0-0:1.0.0.255:a2:get";
        const string Register = "1-0:1.8.0.255";
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);
        using var answers = new SemaphoreSlim(0);
        await using var connector = FakeConnectorWorker.Gated(profile, answers);
        await using LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, "0-0:1.0.0.255");

        await page.ClickAsync(ClockGet);
        await WaitForSpinnerAsync(page, ClockGet);

        // Away to another object and back: the run is still under way, and its button still spins.
        await page.SelectAsync(Register);
        Assert.Contains("data-command=\"1-0:1.8.0.255:a2:get\"", await page.HtmlAsync(), StringComparison.Ordinal);
        await page.SelectAsync("0-0:1.0.0.255");

        string? button = await page.ButtonAsync(ClockGet);
        Assert.NotNull(button);
        Assert.Contains("mud-progress-circular", button, StringComparison.Ordinal);

        // The meter answers only now.
        answers.Release();
        await WaitForNoSpinnerAsync(page, ClockGet);
        Assert.Equal(1, connector.Claims);
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task Get_scaled_keeps_spinning_between_its_two_reads()
    {
        const string Register = "1-0:1.8.0.255";
        string scaled = $"{Register}:a2:scaled";
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);
        await using var connector = FakeConnectorWorker.Slow(profile, TimeSpan.FromMilliseconds(700));
        await using LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, Register);

        await page.ClickAsync(scaled);
        await WaitForSpinnerAsync(page, scaled);

        // The spinner goes only when the whole sequence is over: both reads are in, none dropped it between them.
        await WaitForNoSpinnerAsync(page, scaled);
        Assert.Equal(2, connector.Claims);
        Assert.Equal(ScaledOrder, await IndexesAsync(profile));
        Assert.Equal(2, await FinishedAsync(profile));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task Get_all_reads_every_readable_attribute_in_order()
    {
        const string Clock = "0-0:1.0.0.255";
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);
        await using var connector = FakeConnectorWorker.Succeeding(profile);
        await using LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, Clock);

        await page.ClickAsync($"{Clock}:all");
        await WaitForSpinnerAsync(page, $"{Clock}:all");
        await WaitForNoSpinnerAsync(page, $"{Clock}:all");

        Assert.Equal(ClockAttributes, await IndexesAsync(profile));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task Get_all_stops_at_the_first_failure()
    {
        const string Clock = "0-0:1.0.0.255";
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);
        await using var connector = FakeConnectorWorker.Refusing(profile, "ReadWriteDenied");
        await using LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, Clock);

        await page.ClickAsync($"{Clock}:all");
        await WaitForSpinnerAsync(page, $"{Clock}:all");
        await WaitForNoSpinnerAsync(page, $"{Clock}:all");

        Assert.Equal(1, connector.Claims);
        Assert.Single(await IndexesAsync(profile));
        Assert.DoesNotContain("mud-progress-circular", await page.ButtonAsync($"{Clock}:all") ?? string.Empty, StringComparison.Ordinal);
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task Late_reread_of_a_finished_run_does_not_end_the_next_run()
    {
        const string Register = "1-0:1.8.0.255";
        string scaled = $"{Register}:a2:scaled";
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);
        using var answers = new SemaphoreSlim(0);
        await using var connector = FakeConnectorWorker.Gated(profile, answers);
        await using LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, Register);

        await page.ClickAsync(scaled);
        await WaitForSpinnerAsync(page, scaled);

        // The first read ends; the re-read that sees it end is held on its way back.
        page.Dispatcher.Arm();
        answers.Release();
        await page.Dispatcher.Held.WaitAsync(RunTimeout);

        // A second re-read sees the same end, so the second read starts; the meter has not answered it.
        await page.RefreshAsync();
        DateTime until = DateTime.UtcNow + RunTimeout;
        while (connector.Claims < 2)
        {
            Assert.True(DateTime.UtcNow < until, "The second read never started.");
            await Task.Delay(25);
        }

        // The late re-read comes back with the first read's end: it must not end the second run.
        page.Dispatcher.Release();
        await Task.Delay(1500);
        Assert.Contains("mud-progress-circular", await page.ButtonAsync(scaled) ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(1, await FinishedAsync(profile));

        answers.Release();
        await WaitForNoSpinnerAsync(page, scaled);
        Assert.Equal(ScaledOrder, await IndexesAsync(profile));
        Assert.Equal(2, await FinishedAsync(profile));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public void Result_view_is_the_formatted_value_else_why_there_is_none()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IStringLocalizer english = scope.ServiceProvider.GetRequiredService<IStringLocalizer>();
        CosemRequestItem answered = Item(CosemRequestStatus.Succeeded) with { Index = 3, ResultXml = """<Int16 Value="FF2E" />""" };

        CosemValueView value = CosemRequestText.ResultView(english, answered);
        CosemValueView refused = CosemRequestText.ResultView(english, Item(CosemRequestStatus.Failed, resultCode: "ReadWriteDenied"));
        CosemValueView expired = CosemRequestText.ResultView(english, Item(CosemRequestStatus.Expired));
        CosemValueView nothing = CosemRequestText.ResultView(english, Item(CosemRequestStatus.Succeeded));

        Assert.Contains("-210", value.Text, StringComparison.Ordinal);
        Assert.Equal(answered.ResultXml, value.RawXml);
        Assert.Equal("The meter refused: access denied.", refused.Text);
        Assert.Equal(string.Empty, refused.RawXml);
        Assert.Equal("The meter is not connected.", expired.Text, ignoreCase: true);
        Assert.Equal("This request has no result.", nothing.Text);
    }

    private static async Task WaitForSpinnerAsync(LiveCosemPage page, string command)
    {
        DateTime until = DateTime.UtcNow + RunTimeout;
        while (true)
        {
            string? button = await page.ButtonAsync(command);
            if (button?.Contains("mud-progress-circular", StringComparison.Ordinal) == true)
            {
                return;
            }

            Assert.True(
                DateTime.UtcNow < until,
                $"The button never spun. Button: {button ?? "none"}. Errors: {string.Join(" | ", page.Errors.Select(e => e.Message))}");
            await Task.Delay(25);
        }
    }

    private static async Task WaitForNoSpinnerAsync(LiveCosemPage page, string command)
    {
        DateTime until = DateTime.UtcNow + RunTimeout;
        while ((await page.ButtonAsync(command))?.Contains("mud-progress-circular", StringComparison.Ordinal) == true)
        {
            Assert.True(DateTime.UtcNow < until, "The button never stopped spinning.");
            await Task.Delay(25);
        }
    }

    // How many of the profile's requests are final.
    private async Task<int> FinishedAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM cn.cosem_request WHERE device_profile_id = @Profile AND status = 'succeeded';", new { Profile = profile });
    }

    // The attribute indexes the profile's requests read, in the order they were sent.
    private async Task<int[]> IndexesAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return [.. await connection.QueryAsync<int>(
            "SELECT \"index\" FROM cn.cosem_request WHERE device_profile_id = @Profile ORDER BY requested_at_utc, id;", new { Profile = profile })];
    }

    private static CosemRequestItem Item(
        CosemRequestStatus status, string? error = null, string? resultCode = null, DateTime? completed = null)
    {
        DateTime at = completed ?? DateTime.UtcNow;

        return new CosemRequestItem(
            Guid.CreateVersion7(), "clock.time.get", CosemOperation.Get, 8, "0-0:1.0.0.255", 2, status, resultCode, null, error,
            "someone", at, completed, null);
    }

    private async Task<ErrorOr<TResponse>> SendAsync<TResponse>(
        Sergin.SharedKernel.Application.Commands.Queries.IQuery<TResponse> query, IUserContext? caller = null, Guid? scopeId = null)
    {
        using IServiceScope circuit = factory.Services.CreateScope();

        if (caller is not null)
        {
            circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        }

        if (scopeId is { } scope)
        {
            circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scope);
        }

        return await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(query);
    }

    // A finished one-off run in the root scope, whose single item ended as given and wrote no request.
    private async Task<Guid> InsertRunAsync(string itemStatus, string errorCode, string errorDescription)
    {
        var runId = Guid.CreateVersion7();

        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(
            """
            INSERT INTO cn.task_runs
                (id, trigger, acting_user_id, scope_id, scope_path, command_name, arguments, target_kind, status, started_at_utc,
                 total, succeeded, failed, completed_at_utc)
            VALUES
                (@RunId, 'Manual', @UserId, @ScopeId, @ScopePath::ltree, 'cn.device-profile.read-cosem-object', '{}'::jsonb,
                 'Targets', 'Completed', now(), 1, 0, 1, now());

            INSERT INTO cn.task_run_items (id, run_id, status, attempts, last_activity_at_utc, completed_at_utc, error_code, error_description)
            VALUES (@ItemId, @RunId, @Status, 1, now(), now(), @ErrorCode, @ErrorDescription);
            """,
            new
            {
                RunId = runId,
                ItemId = Guid.CreateVersion7(),
                UserId = Guid.CreateVersion7(),
                ScopeId = AuthorizationScope.RootId,
                ScopePath = AuthorizationScope.RootPath,
                Status = itemStatus,
                ErrorCode = errorCode,
                ErrorDescription = errorDescription,
            });

        return runId;
    }

    // A request row in the given status, written straight to the table; returns the run it belongs to.
    private async Task<Guid> InsertRequestAsync(Guid profile, Guid device, string status, DateTime requestedAtUtc)
    {
        (Guid runId, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);

        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(
            """
            INSERT INTO cn.cosem_request
                (id, device_profile_id, dm_device_id, logical_device_name, task_run_id, task_run_item_id, operation, class_id,
                 obis, "index", catalog_entry, status, error, requested_by_user_id, requested_at_utc, completed_at_utc)
            VALUES
                (@Id, @Profile, @Device, 'LDN-1', @RunId, @ItemId, 'get', 8, '0-0:1.0.0.255', 2, 'clock.time.get', @Status,
                 CASE WHEN @Status = 'expired' THEN 'The meter is not connected.' END, @User, @RequestedAt,
                 CASE WHEN @Status = 'pending' THEN NULL ELSE @RequestedAt END);
            """,
            new
            {
                Id = Guid.CreateVersion7(),
                Profile = profile,
                Device = device,
                RunId = runId,
                ItemId = itemId,
                Status = status,
                User = Guid.CreateVersion7(),
                RequestedAt = requestedAtUtc,
            });

        return runId;
    }

    private sealed class KeyLocalizer : IStringLocalizer
    {
        public LocalizedString this[string name] => new(name, name, resourceNotFound: false);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
