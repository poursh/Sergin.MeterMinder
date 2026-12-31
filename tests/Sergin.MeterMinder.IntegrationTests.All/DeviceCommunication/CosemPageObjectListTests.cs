using System.Data.Common;
using System.Globalization;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Presentation.Localizations;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The COSEM page against the expected firmware's object list: the tree's caption, the differences panel, and the button that
/// makes the meter's objects the firmware's list. The confirm dialog is a <see cref="FakeDialogs"/> that records what it asked.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemPageObjectListTests(SerginWebApiFactory<Program> factory)
{
    private const string Version = "1.1.0";
    private const string Promote = "promote";

    private static readonly DateTime readAt = new(2026, 12, 20, 10, 30, 0, DateTimeKind.Utc);

    private static readonly CosemObjectRow missing = new(3, "1-0:2.8.0.255", 0);
    private static readonly CosemObjectRow extra = new(1, "0-0:96.1.0.255", 0);

    private static readonly CosemObjectRow[] firmwareRows = [ObjectListCases.Clock, ObjectListCases.Energy, missing];
    private static readonly CosemObjectRow[] deviceRows = [ObjectListCases.Clock with { Version = 1 }, ObjectListCases.Energy, extra];

    private static readonly Permission[] allRights =
    [
        DeviceProfilePermissions.CosemRead.Permission,
        DeviceProfilePermissions.Read.Permission,
        DeviceModelProfilePermissions.Read.Permission,
        FirmwareObjectListPermissions.Update.Permission,
    ];

    private readonly CosemCommandValidationTests profiles = new(factory);

    [Fact]
    public async Task Caption_names_the_firmware_list()
    {
        await using Opened opened = await OpenAsync(new() { Firmware = firmwareRows });

        string html = await opened.Page.HtmlAsync();

        Assert.Contains($"From firmware {Version} list", html, StringComparison.Ordinal);
        Assert.DoesNotContain("From the meter", html, StringComparison.Ordinal);
        Assert.Contains($"data-obis=\"{missing.Obis}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Differs_shows_the_three_groups()
    {
        await using Opened opened = await OpenAsync(new() { Firmware = firmwareRows, Device = deviceRows });

        string html = await opened.Page.HtmlAsync();

        Assert.Contains($"Differs from firmware {Version} list", html, StringComparison.Ordinal);
        Assert.Contains("cosem-differences-table", html, StringComparison.Ordinal);
        Assert.Contains("Missing from the meter", html, StringComparison.Ordinal);
        Assert.Contains("Not in the firmware list", html, StringComparison.Ordinal);
        Assert.Contains("0 → 1", html, StringComparison.Ordinal);
        Assert.Contains(missing.Obis, Table(html), StringComparison.Ordinal);
        Assert.Contains(extra.Obis, Table(html), StringComparison.Ordinal);
        Assert.Contains(ObjectListCases.Clock.Obis, Table(html), StringComparison.Ordinal);
        Assert.DoesNotContain(ObjectListCases.Energy.Obis, Table(html), StringComparison.Ordinal);
    }

    // Two classes on one OBIS code: the tree and the panel show both.
    [Fact]
    public async Task Two_classes_on_one_obis_render()
    {
        CosemObjectRow twin = ObjectListCases.Energy with { ClassId = 1 };
        await using Opened tree = await OpenAsync(new() { Firmware = [ObjectListCases.Energy, twin] });
        await using Opened panel = await OpenAsync(new() { Firmware = [ObjectListCases.Energy, twin], Device = [ObjectListCases.Clock] });

        string treeHtml = await tree.Page.HtmlAsync();
        string panelHtml = await panel.Page.HtmlAsync();

        Assert.Contains($"data-obis=\"{twin.Obis}\" data-class=\"3\"", treeHtml, StringComparison.Ordinal);
        Assert.Contains($"data-obis=\"{twin.Obis}\" data-class=\"1\"", treeHtml, StringComparison.Ordinal);
        Assert.Equal(2, Table(panelHtml).Split(twin.Obis).Length - 1);
        Assert.Empty(tree.Page.Errors);
        Assert.Empty(panel.Page.Errors);
    }

    [Fact]
    public async Task Matches_shows_a_closed_panel()
    {
        await using Opened opened = await OpenAsync(new() { Firmware = deviceRows, Device = deviceRows });

        string html = await opened.Page.HtmlAsync();

        Assert.Contains($"Matches firmware {Version} list", html, StringComparison.Ordinal);
        Assert.DoesNotContain("cosem-differences-table", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Other_states_say_why()
    {
        await using Opened noList = await OpenAsync(new() { Device = deviceRows });
        await using Opened notDiscovered = await OpenAsync(new() { Firmware = firmwareRows });

        string withoutList = await noList.Page.HtmlAsync();
        string undiscovered = await notDiscovered.Page.HtmlAsync();

        Assert.Contains("This device's firmware has no object list.", withoutList, StringComparison.Ordinal);
        Assert.DoesNotContain("Discover this meter first.", withoutList, StringComparison.Ordinal);
        Assert.Contains("Discover this meter first.", undiscovered, StringComparison.Ordinal);
        Assert.DoesNotContain("cosem-differences-table", undiscovered, StringComparison.Ordinal);
    }

    // A meter that listed nothing is a result, not a missing one: its empty tree says where it comes from and offers Discover.
    [Fact]
    public async Task Meter_that_listed_nothing_shows_the_caption_and_discover()
    {
        await using Opened opened = await OpenAsync(new() { Firmware = firmwareRows, Device = [] }, DeviceProfilePermissions.CosemRead.Permission);

        string html = await opened.Page.HtmlAsync();

        Assert.Contains("From the meter, read 20 Dec 2026 10:30", html, StringComparison.Ordinal);
        Assert.DoesNotContain("No guided commands", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Any object", html, StringComparison.Ordinal);
        Assert.NotNull(await opened.Page.ButtonAsync("discover"));
        Assert.DoesNotContain("data-obis=", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Promote_hidden_without_the_update_right(bool withoutModelRead)
    {
        Permission without = withoutModelRead
            ? DeviceModelProfilePermissions.Read.Permission
            : FirmwareObjectListPermissions.Update.Permission;
        await using Opened opened = await OpenAsync(
            new() { Firmware = firmwareRows, Device = deviceRows }, [.. allRights.Where(right => right != without)]);

        Assert.Null(await opened.Page.ButtonAsync(Promote));
    }

    [Theory]
    [InlineData(PromoteBlock.NoExpectedFirmware, "No expected firmware", Version)]
    [InlineData(PromoteBlock.FirmwareNotReported, "The meter has not reported its firmware", Version)]
    [InlineData(PromoteBlock.FirmwareDiffers, "Meter reports 2.0.0, expects 1.1.0", "2.0.0")]
    [InlineData(PromoteBlock.NotDiscovered, "Discover first", Version)]
    [InlineData(PromoteBlock.DiscoveredUnderOther, "Discovered under 0.9.0; Discover again", "0.9.0")]
    [InlineData(PromoteBlock.DiscoveredUnderOther, "Discovered before its firmware was read; Discover again", null)]
    public async Task Promote_disabled_says_why(PromoteBlock block, string reason, string? readUnder)
    {
        Setup setup = new() { Firmware = firmwareRows, Device = deviceRows, ReadUnder = readUnder };
        setup = block switch
        {
            PromoteBlock.NoExpectedFirmware => setup with { Expects = false },
            PromoteBlock.FirmwareNotReported => setup with { Reported = null },
            PromoteBlock.FirmwareDiffers => setup with { Reported = "2.0.0" },
            PromoteBlock.NotDiscovered => setup with { Device = null },
            _ => setup,
        };
        await using Opened opened = await OpenAsync(setup);

        string html = await opened.Page.HtmlAsync();
        string button = (await opened.Page.ButtonAsync(Promote))!;

        Assert.Contains("disabled", button, StringComparison.Ordinal);
        Assert.Contains(reason, html, StringComparison.Ordinal);
    }

    // A meter whose objects already equal the list has nothing to promote: the button says so and a click sends nothing.
    [Fact]
    public async Task Promote_MeterMatchesList_DisabledWithAlreadyMatches()
    {
        await using Opened opened = await OpenAsync(new() { Firmware = deviceRows, Device = deviceRows });

        string html = await opened.Page.HtmlAsync();
        string button = (await opened.Page.ButtonAsync(Promote))!;
        await (await opened.Page.ClickAsync(Promote)).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Contains("disabled", button, StringComparison.Ordinal);
        Assert.Contains("Already matches the list", html, StringComparison.Ordinal);
        Assert.Empty(opened.Dialogs.Messages);
        Assert.Equal(Sorted(deviceRows), await ListAsync(opened.FirmwareId));
        Assert.Empty(opened.Page.Errors);
    }

    // Persian culture: the caption's read time is the culture formatter's, not the ISO text; a 1970 time does not throw.
    [Theory]
    [InlineData(2026)]
    [InlineData(1970)]
    public async Task CosemPage_FaCulture_ShowsPersianDates(int year)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("fa-IR");
        try
        {
            var read = new DateTime(year, 12, 20, 10, 30, 0, DateTimeKind.Utc);
            await using Opened opened = await OpenAsync(new() { Firmware = firmwareRows, Device = deviceRows, ReadAt = read });
            ICultureFormatter formatter = opened.Page.Services.GetRequiredService<ICultureFormatter>();

            string html = await opened.Page.HtmlAsync();

            string expected = formatter.DateTime(new DateTimeOffset(read), TimeZoneInfo.Utc);
            Assert.Contains($"From the meter, read {expected}", html, StringComparison.Ordinal);
            Assert.DoesNotContain($"{year}-12-20 10:30", html, StringComparison.Ordinal);
            Assert.Empty(opened.Page.Errors);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public async Task Promote_is_enabled_and_named_when_nothing_blocks()
    {
        await using Opened opened = await OpenAsync(new() { Firmware = firmwareRows, Device = deviceRows });

        string button = (await opened.Page.ButtonAsync(Promote))!;

        Assert.DoesNotContain("disabled", button, StringComparison.Ordinal);
        Assert.Contains($"Use as firmware {Version} list", button, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Promote_confirms_counts_then_replaces()
    {
        await using Opened opened = await OpenAsync(new() { Firmware = firmwareRows, Device = deviceRows });

        await (await opened.Page.ClickAsync(Promote)).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(
            $"Replaces 3 objects of firmware {Version} with 3 from {opened.DeviceText} (Discovered 20 Dec 2026 10:30).",
            Assert.Single(opened.Dialogs.Messages));
        Assert.Equal(Sorted(deviceRows), await ListAsync(opened.FirmwareId));
        string html = await opened.Page.HtmlAsync();
        Assert.Contains($"Matches firmware {Version} list", html, StringComparison.Ordinal);
        Assert.Empty(opened.Page.Errors);
    }

    [Fact]
    public async Task Promote_cancelled_changes_nothing()
    {
        await using Opened opened = await OpenAsync(new() { Firmware = firmwareRows, Device = deviceRows }, confirm: false);

        await (await opened.Page.ClickAsync(Promote)).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Single(opened.Dialogs.Messages);
        Assert.Equal(Sorted(firmwareRows), await ListAsync(opened.FirmwareId));
    }

    [Fact]
    public async Task Promote_without_a_list_says_creates()
    {
        await using Opened opened = await OpenAsync(new() { Device = deviceRows });

        await (await opened.Page.ClickAsync(Promote)).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(
            $"Creates the firmware {Version} list with 3 objects from {opened.DeviceText}.", Assert.Single(opened.Dialogs.Messages));
        Assert.Equal(Sorted(deviceRows), await ListAsync(opened.FirmwareId));
        Assert.Contains($"Matches firmware {Version} list", await opened.Page.HtmlAsync(), StringComparison.Ordinal);
    }

    // The list changed between the confirm and the send: nothing is replaced, the person is told, and the page reads it again.
    [Fact]
    public async Task Promote_refused_as_stale_reloads_and_tells()
    {
        await using Opened opened = await OpenAsync(new() { Firmware = firmwareRows, Device = deviceRows });
        opened.Dialogs.Answer = async _ =>
        {
            await ExecuteAsync(
                "UPDATE dc.firmware_object_list SET row_version = gen_random_uuid() WHERE firmware_version_id = @id;", new { id = opened.FirmwareId });
            await ExecuteAsync(
                "DELETE FROM dc.firmware_cosem_object WHERE firmware_version_id = @id AND obis = @obis;",
                new { id = opened.FirmwareId, obis = missing.Obis });

            return true;
        };

        await (await opened.Page.ClickAsync(Promote)).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(Sorted([.. firmwareRows.Where(row => row != missing)]), await ListAsync(opened.FirmwareId));
        Assert.Contains(opened.Said(), said => said.Contains($"firmware {Version} list was changed", StringComparison.Ordinal));
        string html = await opened.Page.HtmlAsync();
        Assert.DoesNotContain(missing.Obis, Table(html), StringComparison.Ordinal);
        Assert.Empty(opened.Page.Errors);
    }

    // The circuit dies while the confirm is open: nothing is sent.
    [Fact]
    public async Task Promote_not_sent_when_the_page_is_gone_after_the_confirm()
    {
        await using Opened opened = await OpenAsync(new() { Firmware = firmwareRows, Device = deviceRows });
        opened.Dialogs.Answer = async _ =>
        {
            await opened.Page.DisposePageAsync();

            return true;
        };

        await (await opened.Page.ClickAsync(Promote)).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(Sorted(firmwareRows), await ListAsync(opened.FirmwareId));
        Assert.Empty(opened.Said());
    }

    // Someone else created the list between the confirm and the create: it is not overwritten.
    [Fact]
    public async Task Create_refused_as_a_conflict_reloads_and_tells()
    {
        await using Opened opened = await OpenAsync(new() { Device = deviceRows });
        opened.Dialogs.Answer = async _ =>
        {
            await InsertListAsync(opened.FirmwareId, [ObjectListCases.Clock]);

            return true;
        };

        await (await opened.Page.ClickAsync(Promote)).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.Equal([ObjectListCases.Clock], await ListAsync(opened.FirmwareId));
        Assert.Contains(opened.Said(), said => said.Contains($"firmware {Version} list was changed", StringComparison.Ordinal));
        Assert.Contains($"Differs from firmware {Version} list", await opened.Page.HtmlAsync(), StringComparison.Ordinal);
        Assert.Empty(opened.Page.Errors);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------

    private sealed record Setup
    {
        public CosemObjectRow[]? Firmware { get; init; }

        public CosemObjectRow[]? Device { get; init; }

        public bool Expects { get; init; } = true;

        public string? Reported { get; init; } = Version;

        public string? ReadUnder { get; init; } = Version;

        public DateTime ReadAt { get; init; } = readAt;
    }

    private sealed class Opened(LiveCosemPage page, FakeDialogs dialogs, Guid firmwareId, string deviceText) : IAsyncDisposable
    {
        public LiveCosemPage Page => page;

        public FakeDialogs Dialogs => dialogs;

        public Guid FirmwareId => firmwareId;

        public string DeviceText => deviceText;

        public IReadOnlyList<string> Said() =>
            [.. page.Services.GetRequiredService<ISnackbar>().ShownSnackbars.Select(shown => shown.Message ?? string.Empty)];

        public ValueTask DisposeAsync() => page.DisposeAsync();
    }

    private static CosemObjectRow[] Sorted(IEnumerable<CosemObjectRow> rows) =>
        [.. rows.OrderBy(row => row.ClassId).ThenBy(row => row.Obis, StringComparer.Ordinal)];

    // The differences table's markup alone: the tree lists the same OBIS codes.
    private static string Table(string html)
    {
        int at = html.IndexOf("cosem-differences-table", StringComparison.Ordinal);
        Assert.True(at >= 0, "The differences table is not shown.");
        int end = html.IndexOf("</table>", at, StringComparison.Ordinal);

        return html[at..end];
    }

    private async Task<Opened> OpenAsync(Setup setup, params Permission[] rights) => await OpenAsync(setup, true, rights);

    private async Task<Opened> OpenAsync(Setup setup, bool confirm, params Permission[] rights)
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        var firmware = Guid.CreateVersion7();
        await ExecuteAsync(
            """
            INSERT INTO dc.firmware_version (firmware_version_id, device_model_id, version, source_occurred_at_utc)
            SELECT @firmware, device_model_id, @version, now() FROM dc.device_profile WHERE id = @profile;

            UPDATE dc.device_profile
            SET expected_firmware_id = @expected, reported_firmware = @reported,
                reported_firmware_at_utc = CASE WHEN @reported::text IS NULL THEN NULL ELSE now() END
            WHERE id = @profile;
            """,
            new { firmware, version = Version, profile, expected = setup.Expects ? firmware : (Guid?)null, reported = setup.Reported });

        if (setup.Firmware is { } listed)
        {
            await InsertListAsync(firmware, listed);
        }

        if (setup.Device is { } discovered)
        {
            await ExecuteAsync(
                """
                INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count, firmware)
                VALUES (@profile, @readAt, @count, @readUnder);
                """,
                new { profile, readAt = setup.ReadAt, count = discovered.Length, readUnder = setup.ReadUnder });

            foreach (CosemObjectRow row in discovered)
            {
                await ExecuteAsync(
                    """
                    INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
                    VALUES (@profile, @classId, @version, @obis, '[]'::jsonb, '[]'::jsonb, @readAt);
                    """,
                    new { profile, classId = (int)row.ClassId, version = (short)row.Version, obis = row.Obis, readAt = setup.ReadAt });
            }
        }

        string deviceText;
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            Device copy = (await scope.ServiceProvider.GetRequiredService<IDeviceRepository>().GetDeviceAsync(new DeviceReference(device)))!;
            deviceText = copy.DeviceIdText;
        }

        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, [RbacScenario.Read, .. rights.Length == 0 ? allRights : rights]);
        var dialogs = FakeDialogs.Create(confirm);
#pragma warning disable CA2000 // The page is handed to Opened, which disposes it.
        LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, null, null, dialogs.Service);
#pragma warning restore CA2000

        return new Opened(page, dialogs, firmware, deviceText);
    }

    private Task InsertListAsync(Guid firmware, CosemObjectRow[] rows) => Task.Run(async () =>
    {
        await ExecuteAsync(
            """
            INSERT INTO dc.firmware_object_list (firmware_version_id, source, created_at_utc, created_by, row_version)
            VALUES (@firmware, 'Manual', now(), gen_random_uuid(), gen_random_uuid());
            """,
            new { firmware });

        foreach (CosemObjectRow row in rows)
        {
            await ExecuteAsync(
                """
                INSERT INTO dc.firmware_cosem_object (firmware_version_id, class_id, obis, version, created_at_utc, created_by)
                VALUES (@firmware, @classId, @obis, @version, now(), gen_random_uuid());
                """,
                new { firmware, classId = (int)row.ClassId, obis = row.Obis, version = (short)row.Version });
        }
    });

    private async Task<CosemObjectRow[]> ListAsync(Guid firmware)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        IEnumerable<(int ClassId, string Obis, short Version)> rows = await Dapper.SqlMapper.QueryAsync<(int, string, short)>(
            connection,
            "SELECT class_id, obis, version FROM dc.firmware_cosem_object WHERE firmware_version_id = @firmware;",
            new { firmware });

        return Sorted(rows.Select(row => new CosemObjectRow((ushort)row.ClassId, row.Obis, (byte)row.Version)));
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Dapper.SqlMapper.ExecuteAsync(connection, sql, parameters);
    }

    /// <summary>The page's dialog service: a message box answers at once, after its <see cref="Answer"/> hook ran, and records its message.</summary>
    public class FakeDialogs : DispatchProxy
    {
        /// <summary>The messages the page asked to confirm.</summary>
        public List<string> Messages { get; } = [];

        /// <summary>What happens when a message box opens; its result is the person's answer.</summary>
        public Func<string, Task<bool>> Answer { get; set; } = _ => Task.FromResult(true);

        /// <summary>The proxy as the page injects it.</summary>
        internal IDialogService Service { get; private set; } = default!;

        internal static FakeDialogs Create(bool confirm)
        {
            IDialogService proxy = Create<IDialogService, FakeDialogs>();
            var fake = (FakeDialogs)(object)proxy;
            fake.Service = proxy;
            fake.Answer = _ => Task.FromResult(confirm);

            return fake;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name != nameof(IDialogService.ShowMessageBoxAsync) || args is null)
            {
                throw new NotSupportedException(targetMethod?.Name);
            }

            string message = args[1] as string ?? ((MessageBoxOptions)args[0]!).Message ?? string.Empty;
            Messages.Add(message);

            return AskAsync(message);
        }

        private async Task<bool?> AskAsync(string message) => await Answer(message);
    }
}
