using System.Data.Common;
using System.Net;
using Dapper;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The COSEM commands page, <c>/dc/devices/{dmDeviceId}/cosem</c>, prerendered: the tree of a FID2 device's objects grouped by
/// class, the selected object's attribute and method rows by the caller's rights, the "Any object" link only for the
/// free-form permission, the messages for a Generic device without free-form and for a device without
/// a profile, not found for a device out of reach, the history newest first, and the link from DeviceManagement's device.
/// A page rendered for another caller goes through <see cref="HtmlRenderer"/> in a scope holding that caller. The profile
/// buffer's "By date" and "Last rows" run on a <see cref="LiveCosemPage"/> against a <see cref="FakeConnectorWorker"/>.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemPageTests(SerginWebApiFactory<Program> factory)
{
    private const string AnyObject = "Any object";
    private const string ClockObis = "0-0:1.0.0.255";
    private const string BufferObis = "1-0:99.1.0.255";
    private const string ByDate = BufferObis + ":a2:by-date";
    private const string SharedObis = "0-0:25.8.0.255";
    private const string LastRows = BufferObis + ":a2:last-rows";

    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(60);

    private readonly CosemCommandValidationTests profiles = new(factory);
    private readonly GatewayConnectionPanelTests gateways = new(factory);

    [Fact]
    public async Task Page_renders_objects_for_fid2()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(Route(device));
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("COSEM commands", html, StringComparison.Ordinal);
        Assert.Contains(">FID2<", html, StringComparison.Ordinal);
        Assert.Contains("Disconnect control", html, StringComparison.Ordinal);
        Assert.Contains(AnyObject, html, StringComparison.Ordinal);

        // The trail leads back to the DeviceManagement device.
        Assert.Contains($"href=\"/dm/devices/{device}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Any_object_link_hidden_without_permission()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller operatorCaller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemWrite.Permission);
        TestCaller engineer = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemFreeForm.Permission);

        string operatorPage = await RenderAsync(device, operatorCaller, tree.North, ClockObis);
        string engineerPage = await RenderAsync(device, engineer, tree.North, ClockObis);

        Assert.Contains($"data-command=\"{ClockObis}:a2:x-clock.time.set-now\"", operatorPage, StringComparison.Ordinal);
        Assert.DoesNotContain(AnyObject, operatorPage, StringComparison.Ordinal);
        Assert.Contains(AnyObject, engineerPage, StringComparison.Ordinal);

        // Without the write right, the engineer's curated sets are free-form sets: no sync button.
        Assert.Contains($"data-command=\"{ClockObis}:a2:get\"", engineerPage, StringComparison.Ordinal);
        Assert.DoesNotContain(":x-clock.time.set-now", engineerPage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generic_device_without_free_form_shows_no_guided_message()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await profiles.ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemWrite.Permission);

        string html = await RenderAsync(device, caller, tree.North);

        Assert.Contains("No guided commands for this device standard", html, StringComparison.Ordinal);
        Assert.DoesNotContain(AnyObject, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Page_names_the_gateway()
    {
        GatewayConnectionPanelTests.World world = await gateways.WorldAsync();
        GatewayConnectionPanelTests.Device gateway = await gateways.DeviceAsync(world, "gateway", world.GatewayModel);
        GatewayConnectionPanelTests.Device meter = await gateways.MeterAsync(world, "meter", gateway);

        string html = await GetPageAsync(meter.Id);
        string gatewaysOwn = await GetPageAsync(gateway.Id);

        Assert.Contains(">Gateway/DCU<", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/dm/devices/{gateway.Id}\"", html, StringComparison.Ordinal);
        Assert.Contains($">{gateway.IdText}<", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Gateway/DCU<", gatewaysOwn, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Page_does_not_name_a_gateway_the_reader_cannot_see()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        GatewayConnectionPanelTests.World world = await gateways.WorldAsync();
        GatewayConnectionPanelTests.Device gateway = await gateways.DeviceAsync(world, "gateway", world.GatewayModel, tree.South);
        GatewayConnectionPanelTests.Device meter = await gateways.MeterAsync(world, "meter", gateway, tree.North);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        string html = await RenderAsync(meter.Id, caller, tree.North);

        Assert.Contains("Cannot be seen from here", html, StringComparison.Ordinal);
        Assert.DoesNotContain(gateway.IdText, html, StringComparison.Ordinal);
        Assert.DoesNotContain(gateway.Id.ToString(), html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Gateway_offers_no_disconnect()
    {
        GatewayConnectionPanelTests.World world = await gateways.WorldAsync();
        GatewayConnectionPanelTests.Device gateway = await gateways.DeviceAsync(world, "gateway", world.GatewayModel);
        await UseStandardAsync(gateway.Profile, Fid2Standard.StandardCode);

        string html = await GetPageAsync(gateway.Id);

        Assert.Contains(">FID2<", html, StringComparison.Ordinal);
        Assert.Contains(ClockObis, html, StringComparison.Ordinal);
        Assert.Contains("data-command=\"discover\"", html, StringComparison.Ordinal);
        Assert.Contains(AnyObject, html, StringComparison.Ordinal);
        Assert.DoesNotContain("Disconnect control", html, StringComparison.Ordinal);
        Assert.DoesNotContain("0-0:96.3.10.255", html, StringComparison.Ordinal);
        Assert.DoesNotContain(BufferObis, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_goldcard_dcu_lists_its_serial_number_and_firmware()
    {
        GatewayConnectionPanelTests.World world = await gateways.WorldAsync();
        GatewayConnectionPanelTests.Device gateway = await gateways.DeviceAsync(world, "gateway", world.GatewayModel);
        await UseStandardAsync(gateway.Profile, GoldcardDcuStandard.StandardCode);

        string html = await GetPageAsync(gateway.Id);

        Assert.Contains("data-obis=\"0-0:96.1.0.255\"", html, StringComparison.Ordinal);
        Assert.Contains(">DCU serial number<", html, StringComparison.Ordinal);
        Assert.Contains("data-obis=\"0-0:96.1.9.255\"", html, StringComparison.Ordinal);
        Assert.Contains(">DCU firmware version<", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unclaimed_request_says_the_gateway_is_not_connected()
    {
        string html = await LiveHistoryAsync(1, async (profile, device) =>
        {
            await PutUnderAGatewayAsync(profile);
            await InsertFinishedAsync(profile, device, "clock.time.get", 8, ClockObis, 2, DateTime.UtcNow.AddMinutes(-1), status: "expired");
            await ExecuteAsync("UPDATE dc.cosem_request SET error = 'The gateway of this meter is not connected.' WHERE device_profile_id = @Id;", profile);
        });

        Assert.Contains("The gateway of this meter is not connected.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("The meter is not connected.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Waiting_request_says_waiting_for_the_gateway()
    {
        string behind = await LiveHistoryAsync(1, async (profile, device) =>
        {
            await PutUnderAGatewayAsync(profile);
            await InsertFinishedAsync(profile, device, "clock.time.get", 8, ClockObis, 2, DateTime.UtcNow, status: "pending");
        });
        string direct = await LiveHistoryAsync(1, (profile, device) =>
            InsertFinishedAsync(profile, device, "clock.time.get", 8, ClockObis, 2, DateTime.UtcNow, status: "pending"));
        string gatewaysOwn = await LiveHistoryAsync(1, async (profile, device) =>
        {
            await ExecuteAsync(
                "UPDATE dc.device_model SET kind = 'gateway' WHERE device_model_id = (SELECT device_model_id FROM dc.device_profile WHERE id = @Id);", profile);
            await InsertFinishedAsync(profile, device, "clock.time.get", 8, ClockObis, 2, DateTime.UtcNow, status: "pending");
        });

        Assert.Contains("Waiting for the gateway", behind, StringComparison.Ordinal);
        Assert.DoesNotContain("Waiting for the Connector", behind, StringComparison.Ordinal);
        Assert.Contains("Waiting for the Connector", direct, StringComparison.Ordinal);
        Assert.Contains("Waiting for the gateway", gatewaysOwn, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Device_without_profile_shows_no_profile_message()
    {
        (Guid profile, Guid device) = await profiles.ProfileOnDeviceAsync(AuthorizationScope.RootId);
        await ExecuteAsync("DELETE FROM dc.device_profile WHERE id = @Id;", profile);
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device)));

        Assert.Contains("This device has no communication profile", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Register", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Out_of_scope_device_is_not_found()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid inReach) = await profiles.ReadyProfileAsync(tree.Feeder1);
        (_, Guid outOfReach) = await profiles.ReadyProfileAsync(tree.South);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        string refused = await RenderAsync(outOfReach, caller, tree.North);
        string reached = await RenderAsync(inReach, caller, tree.North);

        Assert.Contains("Not found", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("Active energy import", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("Not found", reached, StringComparison.Ordinal);
        Assert.Contains("Active energy import", reached, StringComparison.Ordinal);
    }

    [Fact]
    public async Task History_lists_newest_first()
    {
        DateTime now = DateTime.UtcNow;
        string html = await LiveHistoryAsync(1, async (profile, device) =>
        {
            await InsertFinishedAsync(profile, device, "clock.time.get", 8, "0-0:1.0.0.255", 2, now.AddMinutes(-2));
            await InsertFinishedAsync(profile, device, "disconnect.output-state.get", 70, "0-0:96.3.10.255", 2, now.AddMinutes(-1));
        });

        int history = html.IndexOf("cosem-history", StringComparison.Ordinal);
        Assert.True(history >= 0, "The page has no history.");
        string rows = html[history..];
        int newer = rows.IndexOf("Disconnect control — read output state", StringComparison.Ordinal);
        int older = rows.IndexOf("Clock — read time", StringComparison.Ordinal);
        Assert.True(newer >= 0 && older > newer, $"Expected the newer request first (newer at {newer}, older at {older}).");
    }

    [Fact]
    public async Task Current_request_card_is_gone()
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        await InsertFinishedAsync(profile, device, "clock.time.get", 8, ClockObis, 2, DateTime.UtcNow.AddMinutes(-1));
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device)));

        Assert.DoesNotContain("Current request", html, StringComparison.Ordinal);
        Assert.DoesNotContain("No request has been sent", html, StringComparison.Ordinal);
        Assert.Contains("cosem-history", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task History_rows_have_result_button()
    {
        string html = await LiveHistoryAsync(2, async (profile, device) =>
        {
            await InsertFinishedAsync(profile, device, "clock.time.get", 8, ClockObis, 2, DateTime.UtcNow.AddMinutes(-2));
            await InsertFinishedAsync(profile, device, "clock.time.get", 8, ClockObis, 2, DateTime.UtcNow.AddMinutes(-1));
        });

        string history = html[html.IndexOf("cosem-history", StringComparison.Ordinal)..];
        Assert.Equal(2, history.Split("data-result=\"", StringSplitOptions.None).Length - 1);
        Assert.Contains("aria-label=\"Result\"", history, StringComparison.Ordinal);
        Assert.DoesNotContain("mud-progress-circular", history, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Running_request_shows_spinner_in_history()
    {
        string html = await LiveHistoryAsync(1, (profile, device) =>
            InsertFinishedAsync(profile, device, "clock.time.get", 8, ClockObis, 2, DateTime.UtcNow.AddSeconds(-1), status: "claimed"));

        string history = html[html.IndexOf("cosem-history", StringComparison.Ordinal)..];
        Assert.Contains("mud-progress-circular", history, StringComparison.Ordinal);
        int button = history.IndexOf("data-result=", StringComparison.Ordinal);
        Assert.True(button >= 0, "The running row has no Result button.");
        Assert.Contains("disabled", history[button..history.IndexOf("</button>", button, StringComparison.Ordinal)], StringComparison.Ordinal);
    }

    [Fact]
    public async Task History_pages_ten_rows_with_table_pager()
    {
        DateTime now = DateTime.UtcNow;
        string html = await LiveHistoryAsync(10, async (profile, device) =>
        {
            for (int minutes = 12; minutes >= 1; minutes--)
            {
                await InsertFinishedAsync(profile, device, "clock.time.get", 8, ClockObis, 2, now.AddMinutes(-minutes));
            }
        });

        string history = html[html.IndexOf("cosem-history", StringComparison.Ordinal)..];
        Assert.Equal(10, history.Split("data-result=\"", StringSplitOptions.None).Length - 1);
        Assert.Contains("mud-table-pagination", history, StringComparison.Ordinal);
        Assert.Contains("1-10 of 12", history, StringComparison.Ordinal);
        Assert.DoesNotContain("mud-pagination", history.Replace("mud-table-pagination", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Page_renders_tree_grouped_by_class()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device)));

        // The class names with their ids and counts (four registers), and an object with its name and OBIS code.
        Assert.Contains("Register", html, StringComparison.Ordinal);
        Assert.Contains("class 3", html, StringComparison.Ordinal);
        Assert.Contains("class 8", html, StringComparison.Ordinal);
        Assert.Contains("class 70", html, StringComparison.Ordinal);
        int registers = html.IndexOf("data-class-id=\"3\"", StringComparison.Ordinal);
        Assert.True(registers >= 0, "The tree has no register group.");
        Assert.Contains(">4<", html[registers..html.IndexOf("data-class-id=\"7\"", registers, StringComparison.Ordinal)], StringComparison.Ordinal);
        Assert.Contains("Active energy import", html, StringComparison.Ordinal);
        Assert.Contains("1-0:1.8.0.255", html, StringComparison.Ordinal);
        Assert.Contains("Any object…", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tree_has_no_any_object_link_without_free_form()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemWrite.Permission);

        string html = await RenderAsync(device, caller, tree.North);

        Assert.Contains("Register", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Any object…", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Clock_rows_show_get_and_curated_set()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemWrite.Permission);

        string html = await RenderAsync(device, caller, tree.North, ClockObis);

        Assert.Contains($"data-command=\"{ClockObis}:a3:get\"", html, StringComparison.Ordinal);
        Assert.Contains($"data-command=\"{ClockObis}:a3:set\"", html, StringComparison.Ordinal);
        Assert.Contains($"data-command=\"{ClockObis}:a4:get\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"{ClockObis}:a4:set", html, StringComparison.Ordinal);

        // The methods table: the curated clock has no curated method, so an operator without free-form has no Run.
        Assert.Contains("adjust_to_quarter", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"{ClockObis}:m1:run", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disconnector_methods_have_run_for_operator()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemWrite.Permission);

        string html = await RenderAsync(device, caller, tree.North, "0-0:96.3.10.255");

        Assert.Contains("data-command=\"0-0:96.3.10.255:m1:run\"", html, StringComparison.Ordinal);
        Assert.Contains("data-command=\"0-0:96.3.10.255:m2:run\"", html, StringComparison.Ordinal);
        Assert.Contains("the customer loses power", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Buffer_row_offers_by_date_and_last_rows()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + "?obis=1-0:99.1.0.255"));

        Assert.DoesNotContain("Comes with date and entry reads", html, StringComparison.Ordinal);
        Assert.Contains($"data-command=\"{ByDate}\"", html, StringComparison.Ordinal);
        Assert.Contains($"data-command=\"{LastRows}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("1-0:99.1.0.255:a2:get", html, StringComparison.Ordinal);
        Assert.Contains("1-0:99.1.0.255:a3:get", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[1]", false)]
    [InlineData("[1,2]", true)]
    public async Task Last_rows_follows_the_selectors_the_meter_listed(string selectors, bool offered)
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        await InsertObjectAsync(profile, 7, 1, BufferObis, $$"""[{"index":1,"mode":1},{"index":2,"mode":1,"selectors":{{selectors}}}]""");
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + "?obis=" + BufferObis));

        Assert.Contains($"data-command=\"{ByDate}\"", html, StringComparison.Ordinal);
        Assert.Equal(offered, html.Contains($"data-command=\"{LastRows}\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task By_date_sends_range_in_utc()
    {
        (Guid profile, LiveCosemPage page, FakeConnectorWorker connector) =
            await OpenBufferAsync(index => "<OctetString Value=\"00\" />", TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran"));
        await using (page)
        await using (connector)
        {
            await page.ClickAsync(ByDate);
            await page.TypeAsync("from", "2026-12-14 00:00");
            await page.TypeAsync("to", "2026-12-15 00:00");
            await (await page.ClickAsync(ByDate + ":send")).WaitAsync(RunTimeout);

            // The task writes the request once its item runs.
            await WaitUntilAsync(async () => (await SelectionsAsync(profile)).Count > 0, "The read was never queued.");
            AssertSent(
                2,
                CosemSelection.ByRange(new DateTime(2026, 12, 13, 20, 30, 0, DateTimeKind.Utc), new DateTime(2026, 12, 14, 20, 30, 0, DateTimeKind.Utc)),
                Assert.Single(await SelectionsAsync(profile)));
            Assert.Empty(page.Errors);
        }
    }

    [Fact]
    public async Task Last_rows_reads_entries_in_use_then_newest_rows()
    {
        (IReadOnlyList<(int Index, CosemSelection? Selection)> sent, _) = await LastRowsAsync(192);

        Assert.Collection(
            sent,
            first => AssertSent(7, null, first),
            second => AssertSent(2, CosemSelection.ByEntry(97, 192), second));
    }

    // The row says what to read; once read, the same rows show their times.
    [Fact]
    public async Task Rows_with_times_left_out_are_completed_once_the_layout_is_read()
    {
        const string clock = """<Structure Qty="04"><UInt16 Value="0008" /><OctetString Value="0000010000FF" /><Int8 Value="02" /><UInt16 Value="0000" /></Structure>""";
        (_, LiveCosemPage page, FakeConnectorWorker connector) = await OpenBufferAsync(index => index switch
        {
            2 => """<Array Qty="02"><Structure Qty="01"><OctetString Value="07EA0C0D07171E0000800000" /></Structure><Structure Qty="01"><None /></Structure></Array>""",
            3 => $"""<Array Qty="01">{clock}</Array>""",
            4 => """<UInt32 Value="00000384" />""",
            _ => """<UInt32 Value="00000002" />""",
        });
        await using (page)
        await using (connector)
        {
            await page.ClickAsync(LastRows);
            await (await page.ClickAsync(LastRows + ":send")).WaitAsync(RunTimeout);
            Assert.Contains("1 times the meter left out are not known", await page.HtmlAsync(), StringComparison.Ordinal);

            await (await page.ClickAsync(CosemRowCommands.AllKey(BufferObis))).WaitAsync(RunTimeout);

            string html = await page.HtmlAsync();
            Assert.DoesNotContain("are not known", html, StringComparison.Ordinal);
            Assert.Contains("1 cells the meter left out are filled in", html, StringComparison.Ordinal);
            Assert.Empty(page.Errors);
        }
    }

    // In most control modes the command only arms the meter, so "succeeded" does not mean that the supply is back.
    [Theory]
    [InlineData(0, "The meter reports that the supply is still disconnected.", "Disconnected")]
    [InlineData(1, "The meter reports that the supply is connected.", "Connected")]
    [InlineData(2, "The supply is not back yet. The meter waits for a person to push its button.", "Ready for reconnection")]
    public async Task Reconnect_reads_the_control_state_and_says_it(int state, string message, string shown)
    {
        (IReadOnlyList<int> sent, IReadOnlyList<string> said, string html) =
            await ReconnectAsync(profile => FakeConnectorWorker.Answering(profile, index => index == 3 ? $"<Enum Value=\"{state:X2}\" />" : "<None />"));

        Assert.Equal([2, 3], sent);
        Assert.Equal(message, Assert.Single(said));
        Assert.Contains(shown, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_reconnect_reads_nothing_after_it()
    {
        (IReadOnlyList<int> sent, IReadOnlyList<string> said, _) =
            await ReconnectAsync(profile => FakeConnectorWorker.Refusing(profile, "read-write-denied"));

        Assert.Equal([2], sent);
        Assert.Empty(said);
    }

    [Fact]
    public async Task Last_rows_clamps_to_one()
    {
        (IReadOnlyList<(int Index, CosemSelection? Selection)> sent, _) = await LastRowsAsync(10);

        Assert.Equal(2, sent.Count);
        AssertSent(2, CosemSelection.ByEntry(1, 10), sent[1]);
    }

    [Fact]
    public async Task Last_rows_with_empty_profile_sends_one_read_and_says_no_rows()
    {
        (IReadOnlyList<(int Index, CosemSelection? Selection)> sent, IReadOnlyList<string> said) = await LastRowsAsync(0);

        AssertSent(7, null, Assert.Single(sent));
        Assert.Equal("The profile has no rows.", Assert.Single(said));
    }

    [Fact]
    public async Task Last_rows_with_unreadable_entries_says_so_and_sends_one_read()
    {
        (IReadOnlyList<(int Index, CosemSelection? Selection)> sent, IReadOnlyList<string> said) =
            await LastRowsAsync(_ => "<OctetString Value=\"00\" />");

        AssertSent(7, null, Assert.Single(sent));
        Assert.Equal("The number of rows could not be read.", Assert.Single(said));
    }

    [Fact]
    public async Task Last_rows_device_switch_stops_second_read()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        (_, Guid other) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);
        using var answers = new SemaphoreSlim(0);
        await using var connector = FakeConnectorWorker.Gated(profile, answers, EntriesInUse(192));
        await using LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, BufferObis);

        await page.ClickAsync(LastRows);
        Task sending = await page.ClickAsync(LastRows + ":send");
        await WaitUntilAsync(() => connector.Claims == 1, "The first read was never claimed.");

        // Another device opens while the meter has not answered entries_in_use: the sequence goes no further.
        await page.SwitchDeviceAsync(other);
        answers.Release();
        await sending.WaitAsync(RunTimeout);
        await WaitUntilAsync(async () => await SucceededAsync(profile) == 1, "The first read never ended.");
        await Task.Delay(1000);

        AssertSent(7, null, Assert.Single(await SelectionsAsync(profile)));
        Assert.Equal(1, connector.Claims);
        Assert.Empty(page.Errors);
    }

    // What was typed for one device must not be sent to the next.
    [Fact]
    public async Task An_open_editor_closes_when_the_page_moves_to_another_device()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        (_, Guid other) = await profiles.ReadyProfileAsync();
        const string set = "0-0:1.0.0.255:a2:set";
        await using LiveCosemPage page = await OpenAsDeveloperAsync(device, "0-0:1.0.0.255");
        await page.ClickAsync(set);
        Assert.NotNull(await page.ButtonAsync(set + ":send"));

        await page.SwitchDeviceAsync(other);

        Assert.NotNull(await page.ButtonAsync(set));
        Assert.Null(await page.ButtonAsync(set + ":send"));
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task By_meter_and_date_sends_the_typed_times()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        await using WebApplicationFactory<Program> host = profiles.ByMeterHost();
        await using LiveCosemPage page = await OpenAsDeveloperAsync(
            device, CosemCommandValidationTests.ByMeterStandard.Buffer, host.Services, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran"));
        const string command = CosemCommandValidationTests.ByMeterStandard.Buffer + ":a2:by-meter";

        await page.ClickAsync(command);
        Assert.Contains("The DCU's own clock time.", await page.HtmlAsync(), StringComparison.Ordinal);
        await page.TypeAsync("from", "2026-12-14 00:00");
        await page.TypeAsync("to", "2026-12-15 10:30");
        Assert.True(IsDisabled(await page.ButtonAsync(command + ":send")));
        await page.TypeAsync("meter", " 64601013 ");
        await page.ClickAsync(command + ":send");

        await WaitUntilAsync(() => !page.Dispatcher.Started.IsEmpty, "The read was never started.");
        ReadCosemAttributeCommand sent = Assert.IsType<ReadCosemAttributeCommand>(Assert.Single(page.Dispatcher.Started));
        Assert.Null(sent.Selection);
        Assert.Equal(
            new CosemMeterSelection("64601013", new DateTime(2026, 12, 14, 0, 0, 0, DateTimeKind.Unspecified), new DateTime(2026, 12, 15, 10, 30, 0, DateTimeKind.Unspecified)),
            sent.MeterSelection);
        Assert.Equal(DateTimeKind.Unspecified, sent.MeterSelection!.From.Kind);
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task A_strong_command_waits_for_the_device_name()
    {
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        await using LiveCosemPage page = await OpenAsDeveloperAsync(await DeviceOfAsync(profile), "0-0:96.50.0.255");
        const string reboot = "0-0:96.50.0.255:m139:run";

        await page.ClickAsync(reboot);
        string html = await page.HtmlAsync();
        Assert.Contains("mud-alert-outlined-error", html, StringComparison.Ordinal);
        Assert.Contains($"Type {number} to confirm", html, StringComparison.Ordinal);
        Assert.True(IsDisabled(await page.ButtonAsync(reboot + ":send")));
        await page.TypeAsync("confirm-name", number.ToLowerInvariant());
        Assert.True(IsDisabled(await page.ButtonAsync(reboot + ":send")));
        await page.TypeAsync("confirm-name", number);
        Assert.False(IsDisabled(await page.ButtonAsync(reboot + ":send")));
        await page.ClickAsync(reboot + ":send");

        await WaitUntilAsync(() => !page.Dispatcher.Started.IsEmpty, "The reboot was never started.");
        WriteCosemObjectCommand sent = Assert.IsType<WriteCosemObjectCommand>(Assert.Single(page.Dispatcher.Started));
        Assert.Equal(("goldcard.reboot", number, null, false), (sent.CatalogEntry, sent.ConfirmedName, sent.Value, sent.ValueIsProtected));
        await WaitUntilAsync(async () => await RequestsAsync(profile) == 1, "The reboot was refused.");
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task A_secret_value_leaves_the_page_protected()
    {
        const string secret = "S3cretS3cret";
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        await using LiveCosemPage page = await OpenAsDeveloperAsync(await DeviceOfAsync(profile), "0-0:96.50.30.255");
        const string set = "0-0:96.50.30.255:a2:set";

        await page.ClickAsync(set);
        await page.TypeAsync("confirm-name", number);
        Assert.True(IsDisabled(await page.ButtonAsync(set + ":send")));
        await page.TypeAsync("value", secret);
        Assert.Contains("type=\"password\"", await page.HtmlAsync(), StringComparison.Ordinal);
        await page.ClickAsync(set + ":send");

        await WaitUntilAsync(() => !page.Dispatcher.Started.IsEmpty, "The write was never started.");
        WriteCosemObjectCommand sent = Assert.IsType<WriteCosemObjectCommand>(Assert.Single(page.Dispatcher.Started));
        Assert.True(sent.ValueIsProtected);
        Assert.DoesNotContain(secret, sent.Value!, StringComparison.Ordinal);
        await WaitUntilAsync(async () => await RequestsAsync(profile) == 1, "The write was refused.");
        await WaitUntilAsync(async () => await page.ButtonAsync(set + ":send") is null, "The editor stayed open.");
        Assert.DoesNotContain(secret, await page.HtmlAsync(), StringComparison.Ordinal);
        Assert.Empty(page.Errors);
    }

    // One code, a log object and an image object.
    [Theory]
    [InlineData("49", "upload_url", "image_meters")]
    [InlineData("18", "image_meters", "upload_url")]
    public async Task Two_objects_of_one_code_are_told_apart_by_their_class(string classId, string shown, string other)
    {
        (Guid profile, _) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(await DeviceOfAsync(profile)) + $"?obis=0-0:25.8.0.255&class={classId}"));

        Assert.Contains("Image transfer", html, StringComparison.Ordinal);
        Assert.Contains("Log upload", html, StringComparison.Ordinal);
        Assert.Contains(shown, html, StringComparison.Ordinal);
        Assert.DoesNotContain(other, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_read_meter_list_is_not_spelled_out_on_its_row()
    {
        (Guid profile, _) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        Guid device = await DeviceOfAsync(profile);
        await InsertFinishedAsync(
            profile, device, string.Empty, 1, "0-0:96.54.1.255", 2, DateTime.UtcNow.AddMinutes(-1),
            """<Array Qty="01"><Structure Qty="05"><OctetString Value="313735383030303036343231" /><UInt32 Value="00000006" /><Enum Value="0A" /><Enum Value="01" /><Hidden /></Structure></Array>""");
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + "?obis=0-0:96.54.1.255"));

        Assert.Contains("Meter list", html, StringComparison.Ordinal);
        Assert.Contains("data-command=\"0-0:96.54.1.255:a2:set\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("3137353830", html, StringComparison.Ordinal);
    }

    // The value typed for one command must not turn up in another.
    [Fact]
    public async Task A_closed_editor_forgets_what_was_typed()
    {
        (Guid profile, _) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        await using LiveCosemPage page = await OpenAsDeveloperAsync(await DeviceOfAsync(profile), "0-0:96.50.30.255");
        const string set = "0-0:96.50.30.255:a2:set";

        await page.ClickAsync(set);
        await page.TypeAsync("value", "S3cretS3cret");
        Assert.Contains("S3cretS3cret", await page.HtmlAsync(), StringComparison.Ordinal);
        await page.ClickAsync(set);
        await page.ClickAsync(set);

        Assert.Contains("data-field=\"value\"", await page.HtmlAsync(), StringComparison.Ordinal);
        Assert.DoesNotContain("S3cretS3cret", await page.HtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Editor_refuses_reversed_range()
    {
        (Guid profile, LiveCosemPage page, FakeConnectorWorker connector) = await OpenBufferAsync(EntriesInUse(1));
        await using (page)
        await using (connector)
        {
            await page.ClickAsync(ByDate);
            await page.TypeAsync("from", "2026-12-15 00:00");
            await page.TypeAsync("to", "2026-12-14 00:00");

            Assert.Contains("From must be before To, at most 31 days apart.", await page.HtmlAsync(), StringComparison.Ordinal);
            Assert.Contains("disabled", await page.ButtonAsync(ByDate + ":send") ?? string.Empty, StringComparison.Ordinal);

            // A span over the limit is refused the same way.
            await page.TypeAsync("from", "2026-11-01 00:00");
            await page.TypeAsync("to", "2026-12-14 00:00");
            Assert.Contains("From must be before To, at most 31 days apart.", await page.HtmlAsync(), StringComparison.Ordinal);

            await (await page.ClickAsync(ByDate + ":send")).WaitAsync(RunTimeout);
            await Task.Delay(500);
            Assert.Empty(await SelectionsAsync(profile));
            Assert.Empty(page.Errors);
        }
    }

    [Fact]
    public async Task Latest_value_shows_on_row()
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        await InsertFinishedAsync(
            profile, device, "clock.time-zone.get", 8, ClockObis, 3, DateTime.UtcNow.AddMinutes(-1), """<Int16 Value="FF2E" />""");
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + $"?obis={ClockObis}"));

        Assert.Contains("-210", html, StringComparison.Ordinal);
        int row = html.IndexOf("data-attribute=\"3\"", StringComparison.Ordinal);
        Assert.True(row >= 0, "The panel has no time_zone row.");
        string cells = html[row..html.IndexOf("data-attribute=\"4\"", row, StringComparison.Ordinal)];
        Assert.Contains("-210", cells, StringComparison.Ordinal);
        Assert.Contains("read ", cells, StringComparison.Ordinal);
        Assert.Contains("Not read", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Register_value_shows_scaled_with_its_unit()
    {
        const string registerObis = "1-0:1.8.0.255";
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        await InsertFinishedAsync(
            profile, device, "register.get", 3, registerObis, 2, DateTime.UtcNow.AddMinutes(-1), """<UInt32 Value="00BE7D3E" />""");
        await InsertFinishedAsync(
            profile, device, "register.get", 3, registerObis, 3, DateTime.UtcNow.AddMinutes(-1),
            """<Structure Qty="02"><Int8 Value="FD" /><Enum Value="1E" /></Structure>""");
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + $"?obis={registerObis}"));

        int row = html.IndexOf("data-attribute=\"2\"", StringComparison.Ordinal);
        Assert.True(row >= 0, "The panel has no value row.");
        string cells = html[row..html.IndexOf("data-attribute=\"3\"", row, StringComparison.Ordinal)];
        Assert.Contains("12483.902 Wh", cells, StringComparison.Ordinal);
        Assert.Contains("12483902", cells, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("?obis=9-9:9.9.9.9")]
    [InlineData("")]
    public async Task Unknown_or_missing_obis_selects_the_first_object(string query)
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + query));

        Assert.Contains("data-command=\"0-0:40.0.0.255:a2:get\"", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0-0:1.0.0.255")]
    [InlineData("0.0.1.0.0.255")]
    public async Task Dashed_or_dotted_obis_selects_the_object(string obis)
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + "?obis=" + obis));

        Assert.Contains($"data-command=\"{ClockObis}:a3:get\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_address_with_obis_alone_still_opens_the_object()
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        await InsertObjectAsync(profile, 18, 0, SharedObis, "[]");
        await InsertObjectAsync(profile, 49, 0, SharedObis, "[]");
        HttpClient client = factory.CreateClient();

        string alone = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + "?obis=" + SharedObis));
        string withClass = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + $"?obis={SharedObis}&class=49"));
        string unknownClass = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + $"?obis={SharedObis}&class=nope"));

        Assert.Contains($"data-object=\"18:{SharedObis}\"", alone, StringComparison.Ordinal);
        Assert.Contains($"data-object=\"49:{SharedObis}\"", withClass, StringComparison.Ordinal);
        Assert.Contains($"data-object=\"18:{SharedObis}\"", unknownClass, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Selecting_an_object_puts_its_class_in_the_address()
    {
        (Guid profile, _, LiveCosemPage page) = await OpenSharedAsync();
        await using (page)
        {
            await page.ClickAsync($"select:{SharedObis}:1");

            // With no browser behind it, the navigation manager throws where it would go.
            NavigationException went = Assert.IsType<NavigationException>(Assert.Single(page.Errors));
            Assert.Contains($"obis={Uri.EscapeDataString(SharedObis)}", went.Location, StringComparison.Ordinal);
            Assert.Contains("class=1", went.Location, StringComparison.Ordinal);
            Assert.NotEqual(Guid.Empty, profile);
        }
    }

    [Fact]
    public async Task The_spinner_stays_with_the_object_that_was_sent()
    {
        const string get = SharedObis + ":a2:get";
        (Guid profile, _, LiveCosemPage page) = await OpenSharedAsync();
        using var answers = new SemaphoreSlim(0);
        await using (page)
        await using (var connector = FakeConnectorWorker.Gated(profile, answers))
        {
            await page.SelectAsync(SharedObis, 3);
            await page.ClickAsync(get);
            await WaitUntilAsync(async () => Spins(await page.ButtonAsync(get)), "The button never spun.");

            await page.SelectAsync(SharedObis, 1);
            Assert.False(Spins(await page.ButtonAsync(get)));
            await page.SelectAsync(SharedObis, 3);
            Assert.True(Spins(await page.ButtonAsync(get)));

            answers.Release();
            await WaitUntilAsync(async () => !Spins(await page.ButtonAsync(get)), "The button never stopped.");
            Assert.Equal(1, connector.Claims);

            // The value read belongs to the class it was read from.
            Assert.DoesNotContain("Not read", ValueRow(await page.HtmlAsync()), StringComparison.Ordinal);
            await page.SelectAsync(SharedObis, 1);
            await WaitUntilAsync(
                async () => ValueRow(await page.HtmlAsync()).Contains("Not read", StringComparison.Ordinal), "The other class shows the value.");
            Assert.Empty(page.Errors);
        }
    }

    private static bool Spins(string? button) => button?.Contains("mud-progress-circular", StringComparison.Ordinal) == true;

    private static string ValueRow(string html)
    {
        int row = html.IndexOf("data-attribute=\"2\"", StringComparison.Ordinal);
        Assert.True(row >= 0, "The panel has no value row.");

        return html[row..html.IndexOf("</tr>", row, StringComparison.Ordinal)];
    }

    // A live page of a FID2 meter that listed a register and a data object under one OBIS code.
    private async Task<(Guid Profile, Guid Device, LiveCosemPage Page)> OpenSharedAsync()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        await InsertObjectAsync(profile, 3, 0, SharedObis, """[{"index":2,"mode":1}]""");
        await InsertObjectAsync(profile, 1, 0, SharedObis, """[{"index":2,"mode":1}]""");
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        return (profile, device, await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, SharedObis));
    }

    [Fact]
    public async Task Read_only_operator_sees_no_set()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        string html = await RenderAsync(device, caller, tree.North, ClockObis);

        Assert.Contains($"data-command=\"{ClockObis}:a3:get\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(":set\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(":run\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(":x-", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dm_device_detail_has_cosem_link()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync($"/dm/devices/{device}");

        Assert.Contains("COSEM commands", html, StringComparison.Ordinal);
        Assert.Contains(Route(device), html, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_catalog_entry_has_a_label()
    {
        foreach (CosemCatalogEntry entry in Fid2CosemCatalog.Instance.Entries)
        {
            Assert.NotNull(CosemUiTexts.EntryLabel(entry.Key));
        }
    }

    [Fact]
    public async Task Tree_uses_stored_list_with_caption()
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        await InsertObjectAsync(profile, 8, 0, ClockObis, """[{"index":1,"mode":1},{"index":2,"mode":1}]""");
        await InsertObjectAsync(profile, 3, 0, "1-0:99.99.99.255", """[{"index":1,"mode":1},{"index":2,"mode":1}]""");
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device)));

        Assert.Contains("From the meter, read", html, StringComparison.Ordinal);
        Assert.DoesNotContain("FID2 standard list", html, StringComparison.Ordinal);
        Assert.Contains("data-obis=\"1-0:99.99.99.255\"", html, StringComparison.Ordinal);

        // The clock the standard knows keeps its name; the registers only the standard lists are gone.
        int clock = html.IndexOf($"data-obis=\"{ClockObis}\"", StringComparison.Ordinal);
        Assert.True(clock >= 0, "The tree has no clock.");
        Assert.Contains("<span>Clock</span>", html[clock..html.IndexOf("</button>", clock, StringComparison.Ordinal)], StringComparison.Ordinal);
        Assert.DoesNotContain("Active energy import", html, StringComparison.Ordinal);
        Assert.DoesNotContain("1-0:1.8.0.255", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tree_without_stored_list_says_standard()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device)));

        Assert.Contains("FID2 standard list", html, StringComparison.Ordinal);
        Assert.DoesNotContain("From the meter, read", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Object_list_has_discover_button()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device)));

        int tree = html.IndexOf("cosem-tree", StringComparison.Ordinal);
        int discover = html.IndexOf("data-command=\"discover\"", StringComparison.Ordinal);
        int reload = html.IndexOf("aria-label=\"Reload\"", StringComparison.Ordinal);
        Assert.True(discover >= 0, "The page has no Discover button.");
        Assert.True(tree >= 0 && discover > tree, $"Expected Discover inside the object list (tree at {tree}, discover at {discover}).");
        Assert.True(reload >= 0 && reload < tree, $"Expected Reload in the header, before the object list (reload at {reload}, tree at {tree}).");
        Assert.Contains(">Discover<", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_access_attribute_has_no_get()
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        await InsertObjectAsync(profile, 8, 0, ClockObis, """[{"index":1,"mode":1},{"index":2,"mode":0}]""");
        await InsertObjectAsync(profile, 15, 2, "0-0:40.0.0.255", """[{"index":1,"mode":1},{"index":2,"mode":1}]""");
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + $"?obis={ClockObis}"));

        Assert.Contains($"data-command=\"{ClockObis}:a1:get\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"data-command=\"{ClockObis}:a2:get\"", html, StringComparison.Ordinal);

        // An attribute the meter lists no right for is not refused.
        Assert.Contains($"data-command=\"{ClockObis}:a3:get\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_class_falls_back_to_numbered_attributes()
    {
        const string unknownObis = "0-0:128.0.0.255";
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        await InsertObjectAsync(
            profile, 9999, 0, unknownObis, """[{"index":1,"mode":1},{"index":2,"mode":1},{"index":3,"mode":1}]""");
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemWrite.Permission);

        string html = await RenderAsync(device, caller, tree.North, unknownObis);

        Assert.Contains("attribute 1", html, StringComparison.Ordinal);
        Assert.Contains("attribute 2", html, StringComparison.Ordinal);
        Assert.Contains("attribute 3", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-attribute=\"4\"", html, StringComparison.Ordinal);
        Assert.Contains("unknown type", html, StringComparison.Ordinal);
        for (int index = 1; index <= 3; index++)
        {
            Assert.Contains($"data-command=\"{unknownObis}:a{index}:get\"", html, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(":set\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(":run\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(":x-", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generic_device_with_stored_list_shows_objects_without_writes()
    {
        const string disconnectorObis = "0-0:96.3.10.255";
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1, DeviceStandardCode.Generic);
        await InsertObjectAsync(
            profile, 70, 0, disconnectorObis, """[{"index":1,"mode":1},{"index":2,"mode":1},{"index":3,"mode":1}]""", """[{"index":1,"mode":1}]""");
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemWrite.Permission);

        string html = await RenderAsync(device, caller, tree.North, disconnectorObis);

        Assert.DoesNotContain("No guided commands for this device standard", html, StringComparison.Ordinal);
        Assert.Contains($"data-command=\"{disconnectorObis}:a2:get\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(":set\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(":run\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(":x-", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Object_list_row_has_refresh_tree()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device) + "?obis=0-0:40.0.0.255"));

        Assert.Contains("data-command=\"0-0:40.0.0.255:a2:discover\"", html, StringComparison.Ordinal);
        Assert.Contains("Refresh tree", html, StringComparison.Ordinal);
    }

    private static string Route(Guid device) => $"/dc/devices/{device}/cosem";

    /// <summary>An object the meter listed, written straight to <c>dc.cosem_object</c> with its read record, as a successful Discover stores it.</summary>
    private async Task InsertObjectAsync(
        Guid profile, int classId, int version, string obis, string attributeAccess, string methodAccess = "[]")
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(
            """
            INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
            VALUES (@Profile, @ClassId, @Version, @Obis, CAST(@AttributeAccess AS jsonb), CAST(@MethodAccess AS jsonb), now());

            INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count)
            VALUES (@Profile, now(), 1)
            ON CONFLICT (device_profile_id) DO UPDATE SET object_count = dc.device_object_list_read.object_count + 1;
            """,
            new { Profile = profile, ClassId = classId, Version = (short)version, Obis = obis, AttributeAccess = attributeAccess, MethodAccess = methodAccess });
    }

    // The history is read by the table after its first render, which a prerender never reaches: a live page on a ready device
    // (rows written by insert), once its history shows the expected number of Result buttons.
    private async Task<string> LiveHistoryAsync(int rows, Func<Guid, Guid, Task> insert)
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);
        await insert(profile, device);
        await using LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, null);

        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        string html = await page.HtmlAsync();
        while (html.Split("data-result=\"", StringSplitOptions.None).Length - 1 < rows)
        {
            Assert.True(DateTime.UtcNow < until, "The history never showed its rows.");
            await Task.Delay(25);
            html = await page.HtmlAsync();
        }

        Assert.Empty(page.Errors);

        return html;
    }

    /// <summary>Renders the page as <paramref name="caller"/> in <paramref name="scopeId"/>, as a circuit holding them would.</summary>
    private async Task<string> RenderAsync(Guid device, IUserContext caller, Guid scopeId, string? obis = null)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scopeId);
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost{Route(device)}{(obis is null ? string.Empty : "?obis=" + obis)}");

        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync<CosemPage>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(CosemPage.DeviceId)] = device }));
            await root.QuiescenceTask;

            return WebUtility.HtmlDecode(root.ToHtmlString());
        });
    }

    private static void AssertSent(int index, CosemSelection? selection, (int Index, CosemSelection? Selection) sent)
    {
        Assert.Equal(index, sent.Index);
        Assert.Equal(selection, sent.Selection);
    }

    // The meter's answer to each attribute: entries_in_use (attribute 7) is n, anything else an octet string.
    private static Func<int, string> EntriesInUse(uint n) =>
        index => index == 7 ? $"<UInt32 Value=\"{n:X8}\" />" : "<OctetString Value=\"00\" />";

    // A live page on the load profile of a ready FID2 device, and a Connector that answers its requests.
    private async Task<(Guid Profile, LiveCosemPage Page, FakeConnectorWorker Connector)> OpenBufferAsync(
        Func<int, string> results, TimeZoneInfo? zone = null)
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);
        var connector = FakeConnectorWorker.Answering(profile, results);
        LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, BufferObis, zone);

        return (profile, page, connector);
    }

    private async Task<(IReadOnlyList<int> Sent, IReadOnlyList<string> Said, string Html)> ReconnectAsync(Func<Guid, FakeConnectorWorker> meter)
    {
        const string reconnect = "0-0:96.3.10.255:m2:run";
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemWrite.Permission);
        await using FakeConnectorWorker connector = meter(profile);
        await using LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, "0-0:96.3.10.255");

        await page.ClickAsync(reconnect);
        await (await page.ClickAsync(reconnect + ":send")).WaitAsync(RunTimeout);

        // Without a second request the click ends when the first is queued.
        await WaitUntilAsync(async () => (await SelectionsAsync(profile)).Count > 0, "The command was never queued.");
        await WaitUntilAsync(async () => !(await page.ButtonAsync(reconnect) ?? string.Empty).Contains("mud-progress-circular", StringComparison.Ordinal), "The command never ended.");
        Assert.Empty(page.Errors);
        string[] said = [.. page.Services.GetRequiredService<ISnackbar>().ShownSnackbars.Select(item => item.Message ?? string.Empty)];

        return ([.. (await SelectionsAsync(profile)).Select(item => item.Index)], said, await page.HtmlAsync());
    }

    // "Last rows" with the default row count, on a meter whose entries_in_use is n: what was sent, and what the page said.
    private Task<(IReadOnlyList<(int Index, CosemSelection? Selection)> Sent, IReadOnlyList<string> Said)> LastRowsAsync(uint n) =>
        LastRowsAsync(EntriesInUse(n));

    private async Task<(IReadOnlyList<(int Index, CosemSelection? Selection)> Sent, IReadOnlyList<string> Said)> LastRowsAsync(
        Func<int, string> results)
    {
        (Guid profile, LiveCosemPage page, FakeConnectorWorker connector) = await OpenBufferAsync(results);
        await using (page)
        await using (connector)
        {
            await page.ClickAsync(LastRows);
            Assert.Contains($"value=\"{CosemAccessSelection.DefaultLastRows}\"", await page.HtmlAsync(), StringComparison.Ordinal);
            await (await page.ClickAsync(LastRows + ":send")).WaitAsync(RunTimeout);

            Assert.DoesNotContain("mud-progress-circular", await page.ButtonAsync(LastRows) ?? string.Empty, StringComparison.Ordinal);
            Assert.Empty(page.Errors);
            string[] said = [.. page.Services.GetRequiredService<ISnackbar>().ShownSnackbars.Select(shown => shown.Message ?? string.Empty)];

            return (await SelectionsAsync(profile), said);
        }
    }

    // The attribute and the selection of each of the profile's requests, in the order they were sent.
    private async Task<IReadOnlyList<(int Index, CosemSelection? Selection)>> SelectionsAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        IEnumerable<(int Index, short? Selector, string? Xml)> rows = await connection.QueryAsync<(int, short?, string?)>(
            """
            SELECT "index", access_selector, access_xml FROM dc.cosem_request
            WHERE device_profile_id = @Profile ORDER BY requested_at_utc, id;
            """,
            new { Profile = profile });

        return [.. rows.Select(row => (row.Index, CosemAccessSelection.Read((byte?)row.Selector, row.Xml)))];
    }

    private static bool IsDisabled(string? button) => (button ?? throw new InvalidOperationException("No such button.")).Contains("disabled=\"True\"", StringComparison.Ordinal);

    // The development user, who may do anything.
    private async Task<LiveCosemPage> OpenAsDeveloperAsync(Guid device, string obis, IServiceProvider? services = null, TimeZoneInfo? zone = null)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        return await LiveCosemPage.OpenAsync(
            services ?? factory.Services, device, scope.ServiceProvider.GetRequiredService<IUserContext>(), AuthorizationScope.RootId, obis, zone);
    }

    private async Task<Guid> DeviceOfAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await connection.ExecuteScalarAsync<Guid>("SELECT device_id FROM dc.device_profile WHERE id = @Profile;", new { Profile = profile });
    }

    private async Task<int> RequestsAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await connection.ExecuteScalarAsync<int>("SELECT count(*) FROM dc.cosem_request WHERE device_profile_id = @Profile;", new { Profile = profile });
    }

    private async Task<int> SucceededAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM dc.cosem_request WHERE device_profile_id = @Profile AND status = 'succeeded';", new { Profile = profile });
    }

    private static Task WaitUntilAsync(Func<bool> done, string message) => WaitUntilAsync(() => Task.FromResult(done()), message);

    private static async Task WaitUntilAsync(Func<Task<bool>> done, string message)
    {
        DateTime until = DateTime.UtcNow + RunTimeout;
        while (!await done())
        {
            Assert.True(DateTime.UtcNow < until, message);
            await Task.Delay(25);
        }
    }

    /// <summary>A request the meter already answered, written straight to the table: the history and the card only read it.</summary>
    private async Task InsertFinishedAsync(
        Guid profile, Guid device, string entry, int classId, string obis, int index, DateTime requestedAtUtc,
        string resultXml = "<Boolean Value=\"false\" />", string status = "succeeded")
    {
        (Guid runId, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);

        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(
            """
            INSERT INTO dc.cosem_request
                (id, device_profile_id, dm_device_id, logical_device_name, task_run_id, task_run_item_id, operation, class_id,
                 obis, "index", catalog_entry, status, result_xml, requested_by_user_id, requested_at_utc, completed_at_utc)
            VALUES
                (@Id, @Profile, @Device, 'LDN-1', @RunId, @ItemId, 'get', @ClassId, @Obis, @Index, @Entry, @Status,
                 @ResultXml, @User, @RequestedAt, CASE WHEN @Status = 'succeeded' THEN @RequestedAt END);
            """,
            new
            {
                Id = Guid.CreateVersion7(),
                Profile = profile,
                Device = device,
                RunId = runId,
                ItemId = itemId,
                ClassId = classId,
                Obis = obis,
                Index = index,
                Entry = entry,
                User = Guid.CreateVersion7(),
                RequestedAt = requestedAtUtc,
                ResultXml = status == "succeeded" ? resultXml : null,
                Status = status,
            });
    }

    /// <summary>Device Communication's copy of a link alone: enough for what the page says of the requests.</summary>
    private Task PutUnderAGatewayAsync(Guid profile)
        => ExecuteAsync("UPDATE dc.device_profile SET gateway_device_id = gen_random_uuid() WHERE id = @Id;", profile);

    private async Task UseStandardAsync(Guid profile, DeviceStandardCode standard)
    {
        const string model = "SELECT device_model_id FROM dc.device_profile WHERE id = @Id";
        await WaitUntilAsync(
            async () =>
            {
                using IServiceScope scope = factory.Services.CreateScope();
                using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

                return await connection.ExecuteAsync(
                    $"UPDATE dc.device_model_profile SET standard = @Standard WHERE device_model_id = ({model});", new { Id = profile, Standard = standard.Value }) == 1;
            },
            "The model never got its profile.");
    }

    /// <summary>The page as the development user sees it.</summary>
    private async Task<string> GetPageAsync(Guid device)
    {
        using HttpClient client = factory.CreateClient();

        return WebUtility.HtmlDecode(await client.GetStringAsync(Route(device)));
    }

    private async Task ExecuteAsync(string sql, Guid id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(sql, new { Id = id });
    }
}
