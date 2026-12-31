using System.Data.Common;
using System.Net;
using System.Reflection;
using ErrorOr;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Add;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.FirmwareObjectLists.Components;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.FirmwareObjectLists.Pages;
using MediatR;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Pages;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// A firmware version's object list page, <c>/dc/firmware-versions/{id}/objects</c>: its header (model, version, source, last
/// change), the counts of the devices that expect the version as links to the filtered device profile list, the objects sorted
/// by class then OBIS code, the actions the reader holds the right for, and the refusals. The page is requested the way a
/// browser's first request is, so what shows is the prerender.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class FirmwareObjectListPageTests(SerginWebApiFactory<Program> factory)
{
    private const string Version = "2.1.0";

    private static readonly CosemObjectRow Clock = new(8, "0-0:1.0.0.255", 0);
    private static readonly CosemObjectRow Energy = new(3, "1-0:1.8.0.255", 1);
    private static readonly CosemObjectRow SerialNumber = new(1, "0-0:96.1.0.255", 2);

    [Fact]
    public async Task Header_ShowsLabelledCounts()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock, Energy, SerialNumber);
        await ExpectingDeviceAsync(seed.Firmware);
        await ExpectingDeviceAsync(seed.Firmware, Energy);

        string html = await GetAsync(seed.Firmware);

        Assert.Contains("Firmware object list", html, StringComparison.Ordinal);
        Assert.Contains(seed.ModelName, html, StringComparison.Ordinal);
        Assert.Contains(Version, html, StringComparison.Ordinal);
        Assert.Contains("Edited by hand", html, StringComparison.Ordinal);
        Assert.Contains("Devices expecting: 2", html, StringComparison.Ordinal);
        Assert.Contains("Differ: 1", html, StringComparison.Ordinal);
        int first = html.IndexOf(SerialNumber.Obis, StringComparison.Ordinal);
        int second = html.IndexOf(Energy.Obis, StringComparison.Ordinal);
        int third = html.IndexOf(Clock.Obis, StringComparison.Ordinal);
        Assert.True(first > 0 && first < second && second < third, "The objects are sorted by class id, then OBIS code.");
        Assert.Contains("1 Data", html, StringComparison.Ordinal);
        Assert.Contains("3 Register", html, StringComparison.Ordinal);
        Assert.Contains("8 Clock", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Promoted_header_names_device_and_time()
    {
        Seed seed = await SeedAsync();
        var readAt = new DateTime(2026, 12, 7, 9, 30, 0, DateTimeKind.Utc);
        string device = $"meter-{Guid.CreateVersion7():N}";
        await InsertAsync(
            FirmwareObjectList.Promote(
                new FirmwareVersionReference(seed.Firmware), new PromotedFrom(new DeviceProfileId(Guid.CreateVersion7()), device, readAt), [Clock]));

        string html = await GetAsync(seed.Firmware);

        Assert.Contains($"Promoted from {device}, discovered ", html, StringComparison.Ordinal);
        Assert.Contains("2026", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Edited by hand", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Manual_header()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock);

        string html = await GetAsync(seed.Firmware);

        Assert.Contains("Edited by hand", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Promoted from", html, StringComparison.Ordinal);
        Assert.Contains("Last change", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Counts_link_to_the_filtered_list()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock);
        await ExpectingDeviceAsync(seed.Firmware, Energy);

        string html = await GetAsync(seed.Firmware);

        Assert.Equal($"/dc/device-profiles?firmware={seed.Firmware}", DeviceProfileListLink.To(seed.Firmware));
        Assert.Contains($"href=\"/dc/device-profiles?firmware={seed.Firmware}\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/dc/device-profiles?firmware={seed.Firmware}&differs=true\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_list_offers_create()
    {
        Seed seed = await SeedAsync();

        string html = await GetAsync(seed.Firmware);

        Assert.Contains("data-command=\"create-list\"", html, StringComparison.Ordinal);
        Assert.Contains("This firmware version has no object list.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-command=\"add-object\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-command=\"clear-list\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-command=\"delete-list\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_list_offers_the_standards_list_when_it_has_objects()
    {
        const string button = "data-command=\"create-from-standard\"";
        Seed goldcard = await SeedAsync();
        Seed generic = await SeedAsync();
        await FirmwareStandardSeed.UseStandardAsync(factory.Services, goldcard.Firmware, GoldcardDcuStandard.StandardCode, "gateway");
        await FirmwareStandardSeed.UseStandardAsync(factory.Services, generic.Firmware, DeviceStandardCode.Generic, "gateway");
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(AuthorizationScope.RootId, DeviceModelProfilePermissions.Read.Permission);

        string html = await GetAsync(goldcard.Firmware);
        Assert.Contains(button, html, StringComparison.Ordinal);
        Assert.Contains("Create from the standard's list", html, StringComparison.Ordinal);
        Assert.DoesNotContain(button, await GetAsync(generic.Firmware), StringComparison.Ordinal);
        Assert.DoesNotContain(button, await GetAsync(goldcard.Firmware, reader), StringComparison.Ordinal);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        await using LivePage page = await LivePage.OpenAsync(scope, goldcard.Firmware, null);
        await page.InvokeAsync(host => host.CreateFromStandardAsync());

        Assert.DoesNotContain(button, page.Html(), StringComparison.Ordinal);
        Assert.Contains("0-0:96.50.0.255", page.Html(), StringComparison.Ordinal);

        // The standard names the classes the page has no name for.
        Assert.Contains("18 Image transfer", page.Html(), StringComparison.Ordinal);
        Assert.Contains("49 Log upload", page.Html(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_offers_its_actions_and_rows_theirs()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock);

        string html = await GetAsync(seed.Firmware);

        Assert.Contains("data-command=\"add-object\"", html, StringComparison.Ordinal);
        Assert.Contains("data-command=\"clear-list\"", html, StringComparison.Ordinal);
        Assert.Contains("data-command=\"delete-list\"", html, StringComparison.Ordinal);
        Assert.Contains("data-command=\"history\"", html, StringComparison.Ordinal);
        Assert.Contains("data-command=\"change-version\"", html, StringComparison.Ordinal);
        Assert.Contains("data-command=\"remove\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-command=\"create-list\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_or_removed_firmware_is_not_found()
    {
        Seed removed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(removed.Firmware)), Clock);
        await ExecuteAsync("UPDATE dc.firmware_version SET removed_at_utc = now() WHERE firmware_version_id = @Firmware;", new { removed.Firmware });

        foreach (Guid id in new[] { Guid.CreateVersion7(), removed.Firmware })
        {
            string html = await GetAsync(id);

            Assert.Contains("not found", html, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Clock.Obis, html, StringComparison.Ordinal);
            Assert.DoesNotContain("data-command=\"create-list\"", html, StringComparison.Ordinal);
            Assert.DoesNotContain("data-command=\"add-object\"", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Without_update_right_no_actions()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock);
        Seed bare = await SeedAsync();
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller caller = await tree.CreateGrantedCallerAsync(AuthorizationScope.RootId, DeviceModelProfilePermissions.Read.Permission);

        string html = await GetAsync(seed.Firmware, caller);
        string noList = await GetAsync(bare.Firmware, caller);

        Assert.Contains(Clock.Obis, html, StringComparison.Ordinal);
        Assert.Contains("data-command=\"history\"", html, StringComparison.Ordinal);
        foreach (string command in new[] { "add-object", "clear-list", "delete-list", "change-version", "remove" })
        {
            Assert.DoesNotContain($"data-command=\"{command}\"", html, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("data-command=\"create-list\"", noList, StringComparison.Ordinal);
        Assert.Contains("This firmware version has no object list.", noList, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_read_right_is_refused()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock);
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        string html = await GetAsync(seed.Firmware, caller);

        Assert.DoesNotContain(Clock.Obis, html, StringComparison.Ordinal);
        Assert.DoesNotContain(seed.ModelName, html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-command=\"add-object\"", html, StringComparison.Ordinal);
        Assert.Contains("not allowed", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Add_dialog_shows_errors_under_fields_and_keeps_input()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Versioned<FirmwareObjectListResponse> loaded = await LoadAsync(dispatcher, seed.Firmware);

        // The command refuses every field that fails at once; the dialog shows each under its own field.
        string classMessage = await RefusalAsync(dispatcher, seed.Firmware, loaded.Version, 70000, "1-0:1.8.0.255", 0, "ClassId");
        string obisMessage = await RefusalAsync(dispatcher, seed.Firmware, loaded.Version, 8, "bad", 0, "Obis");
        string versionMessage = await RefusalAsync(dispatcher, seed.Firmware, loaded.Version, 8, "1-0:1.8.0.255", 300, "Version");

        await using DialogHost host = await DialogHost.OpenAsync(scope);

        await host.RenderAsync.InvokeAsync(async () =>
        {
            IDialogReference reference = await host.ShowAsync(seed.Firmware, null, loaded.Version);
            var dialog = (FirmwareObjectDialog)reference.Dialog!;
            dialog.ClassId = 70000;
            dialog.Obis = "bad";
            dialog.ObjectVersion = 300;

            await dialog.SaveAsync();
            DialogHost.Refresh(dialog);
            string html = host.Html();

            Assert.False(reference.Result.IsCompleted, "a refusal keeps the dialog open");
            Assert.Contains(classMessage, html, StringComparison.Ordinal);
            Assert.Contains(obisMessage, html, StringComparison.Ordinal);
            Assert.Contains(versionMessage, html, StringComparison.Ordinal);
            Assert.Contains("value=\"bad\"", html, StringComparison.Ordinal);
            Assert.Contains("70000", html, StringComparison.Ordinal);
            Assert.Contains("300", html, StringComparison.Ordinal);
            Assert.Equal(70000, dialog.ClassId);
            Assert.Equal("bad", dialog.Obis);
            Assert.Equal(300, dialog.ObjectVersion);
            Assert.Equal(loaded.Version, dialog.HeldVersion);

            dialog.ClassId = 8;
            await dialog.SaveAsync();
            DialogHost.Refresh(dialog);
            html = host.Html();

            Assert.DoesNotContain(classMessage, html, StringComparison.Ordinal);
            Assert.Contains(obisMessage, html, StringComparison.Ordinal);
            Assert.Contains(versionMessage, html, StringComparison.Ordinal);

            dialog.Obis = "1-0:1.8.0.255";
            await dialog.SaveAsync();
            DialogHost.Refresh(dialog);
            html = host.Html();

            Assert.DoesNotContain(obisMessage, html, StringComparison.Ordinal);
            Assert.Contains(versionMessage, html, StringComparison.Ordinal);
            Assert.False(reference.Result.IsCompleted);
        });

        Assert.Single((await LoadAsync(dispatcher, seed.Firmware)).Value.Objects);
    }

    [Fact]
    public async Task Dialog_EmptyClass_ShowsNotEmptyAndSendsNothing()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Versioned<FirmwareObjectListResponse> loaded = await LoadAsync(dispatcher, seed.Firmware);
        await using DialogHost host = await DialogHost.OpenAsync(scope);

        await host.RenderAsync.InvokeAsync(async () =>
        {
            IDialogReference reference = await host.ShowAsync(seed.Firmware, null, loaded.Version);
            var dialog = (FirmwareObjectDialog)reference.Dialog!;
            dialog.ClassId = null;
            dialog.Obis = "1-0:1.8.0.255";
            dialog.ObjectVersion = null;

            await dialog.SaveAsync();
            DialogHost.Refresh(dialog);
            string html = System.Net.WebUtility.HtmlDecode(host.Html());

            Assert.False(reference.Result.IsCompleted, "an empty number keeps the dialog open");
            Assert.Contains("'Class' must not be empty.", html, StringComparison.Ordinal);
            Assert.Contains("'Version' must not be empty.", html, StringComparison.Ordinal);

            dialog.ClassId = 8;
            await dialog.SaveAsync();
            DialogHost.Refresh(dialog);
            html = System.Net.WebUtility.HtmlDecode(host.Html());

            Assert.DoesNotContain("Class' must not be empty", html, StringComparison.Ordinal);
            Assert.Contains("'Version' must not be empty.", html, StringComparison.Ordinal);
        });

        Assert.Single((await LoadAsync(dispatcher, seed.Firmware)).Value.Objects);
        Assert.Equal(loaded.Version, (await LoadAsync(dispatcher, seed.Firmware)).Version);
    }

    [Fact]
    public async Task Stale_edit_reloads_and_keeps_the_dialog()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Versioned<FirmwareObjectListResponse> loaded = await LoadAsync(dispatcher, seed.Firmware);

        // Something else changes the list after the page read it.
        Assert.False((await dispatcher.SendVersionedAsync(
            new AddFirmwareObjectCommand(new FirmwareVersionReference(seed.Firmware), Energy.ClassId, Energy.Obis, Energy.Version), loaded.Version)).IsError);

        await using DialogHost host = await DialogHost.OpenAsync(scope);

        await host.RenderAsync.InvokeAsync(async () =>
        {
            IDialogReference reference = await host.ShowAsync(seed.Firmware, null, loaded.Version);
            var dialog = (FirmwareObjectDialog)reference.Dialog!;
            dialog.ClassId = SerialNumber.ClassId;
            dialog.Obis = SerialNumber.Obis;
            dialog.ObjectVersion = SerialNumber.Version;

            await dialog.SaveAsync();
            DialogHost.Refresh(dialog);

            Assert.False(reference.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.NotEqual(loaded.Version, dialog.HeldVersion);
            Assert.Contains("The list changed while this dialog was open", host.Html(), StringComparison.Ordinal);
            Assert.Equal(SerialNumber.Obis, dialog.Obis);

            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        Assert.Equal(
            [SerialNumber, Energy, Clock],
            (await LoadAsync(dispatcher, seed.Firmware)).Value.Objects.OrderBy(row => row.ClassId).ToArray());
    }

    [Fact]
    public async Task Change_version_dialog_changes_only_the_version()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock, Energy);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Versioned<FirmwareObjectListResponse> loaded = await LoadAsync(dispatcher, seed.Firmware);
        await using DialogHost host = await DialogHost.OpenAsync(scope);

        await host.RenderAsync.InvokeAsync(async () =>
        {
            IDialogReference reference = await host.ShowAsync(seed.Firmware, Energy, loaded.Version);
            var dialog = (FirmwareObjectDialog)reference.Dialog!;

            Assert.Equal((int)Energy.ClassId, dialog.ClassId);
            Assert.Equal(Energy.Obis, dialog.Obis);
            dialog.ObjectVersion = 4;
            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        Assert.Equal(
            [Energy with { Version = 4 }, Clock],
            (await LoadAsync(dispatcher, seed.Firmware)).Value.Objects.OrderBy(row => row.ClassId).ToArray());
    }

    [Fact]
    public async Task Clear_and_delete_confirm()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock, Energy);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        var dialogs = CosemPageObjectListTests.FakeDialogs.Create(confirm: false);
        await using LivePage page = await LivePage.OpenAsync(scope, seed.Firmware, dialogs.Service);

        // Declined: both ask, nothing changes.
        await page.InvokeAsync(host => host.ClearAsync());
        await page.InvokeAsync(host => host.DeleteListAsync());

        Assert.Equal(
            [
                $"Remove all 2 objects from the list of firmware {Version}? The list stays, empty.",
                $"Delete the object list of firmware {Version}? Its devices then have no firmware list to compare with.",
            ],
            dialogs.Messages);
        Assert.Equal(2, (await LoadAsync(dispatcher, seed.Firmware)).Value.Objects.Count);

        // Confirmed: Clear leaves an empty list, Delete leaves none.
        dialogs.Answer = _ => Task.FromResult(true);
        await page.InvokeAsync(host => host.ClearAsync());
        Assert.Empty((await LoadAsync(dispatcher, seed.Firmware)).Value.Objects);
        Assert.Contains("The list is empty.", page.Html(), StringComparison.Ordinal);

        await page.InvokeAsync(host => host.DeleteListAsync());
        ErrorOr<FirmwareObjectListHeader> header = await dispatcher.SendAsync(new GetFirmwareObjectListHeaderQueryCommand(seed.Firmware));
        Assert.False(header.Value.HasList);
        Assert.Contains("data-command=\"create-list\"", page.Html(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stale_remove_reads_the_list_again_and_the_next_one_succeeds()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock, Energy);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await using LivePage page = await LivePage.OpenAsync(scope, seed.Firmware, null);

        // Something else changes the list after the page read it.
        Assert.False((await dispatcher.SendVersionedAsync(
            new AddFirmwareObjectCommand(new FirmwareVersionReference(seed.Firmware), SerialNumber.ClassId, SerialNumber.Obis, SerialNumber.Version),
            (await LoadAsync(dispatcher, seed.Firmware)).Version)).IsError);
        Assert.DoesNotContain(SerialNumber.Obis, page.Html(), StringComparison.Ordinal);

        await page.InvokeAsync(host => host.RemoveAsync(Clock));

        // Refused as stale, and the page now shows what the list holds.
        Assert.Equal(3, (await LoadAsync(dispatcher, seed.Firmware)).Value.Objects.Count);
        Assert.Contains(SerialNumber.Obis, page.Html(), StringComparison.Ordinal);

        await page.InvokeAsync(host => host.RemoveAsync(Clock));

        Assert.Equal([SerialNumber, Energy], (await LoadAsync(dispatcher, seed.Firmware)).Value.Objects.OrderBy(row => row.ClassId).ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_change_during_the_confirm_changes_nothing_and_the_page_shows_it(bool clear)
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock, Energy);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        var dialogs = CosemPageObjectListTests.FakeDialogs.Create(confirm: true);
        await using LivePage page = await LivePage.OpenAsync(scope, seed.Firmware, dialogs.Service);

        // Something else changes the list while the question is open.
        dialogs.Answer = async _ =>
        {
            Assert.False((await dispatcher.SendVersionedAsync(
                new AddFirmwareObjectCommand(new FirmwareVersionReference(seed.Firmware), SerialNumber.ClassId, SerialNumber.Obis, SerialNumber.Version),
                (await LoadAsync(dispatcher, seed.Firmware)).Version)).IsError);

            return true;
        };

        await page.InvokeAsync(host => clear ? host.ClearAsync() : host.DeleteListAsync());

        // Sent at the version the person was shown, so refused as stale: the list is as the other change left it.
        Assert.Equal(3, (await LoadAsync(dispatcher, seed.Firmware)).Value.Objects.Count);
        Assert.Contains(SerialNumber.Obis, page.Html(), StringComparison.Ordinal);
        Assert.NotEmpty(scope.ServiceProvider.GetRequiredService<ISnackbar>().ShownSnackbars);
    }

    [Fact]
    public async Task A_double_click_opens_one_confirm()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        var dialogs = CosemPageObjectListTests.FakeDialogs.Create(confirm: true);
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        dialogs.Answer = _ => answer.Task;
        await using LivePage page = await LivePage.OpenAsync(scope, seed.Firmware, dialogs.Service);

        Task first = page.InvokeAsync(host => host.ClearAsync());
        await page.InvokeAsync(host => host.ClearAsync());
        await page.InvokeAsync(host => host.DeleteListAsync());

        Assert.Single(dialogs.Messages);
        answer.SetResult(true);
        await first;

        Assert.Single(dialogs.Messages);
        Assert.Empty((await LoadAsync(dispatcher, seed.Firmware)).Value.Objects);
    }

    [Fact]
    public async Task A_page_disposed_during_the_confirm_sends_nothing()
    {
        Seed seed = await SeedAsync();
        await InsertAsync(FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(seed.Firmware)), Clock);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        var dialogs = CosemPageObjectListTests.FakeDialogs.Create(confirm: true);
        await using LivePage page = await LivePage.OpenAsync(scope, seed.Firmware, dialogs.Service);
        dialogs.Answer = async _ =>
        {
            await page.DisposePageAsync();

            return true;
        };

        await page.InvokeAsync(host => host.ClearAsync());

        Assert.Single((await LoadAsync(dispatcher, seed.Firmware)).Value.Objects);
        Assert.Empty(scope.ServiceProvider.GetRequiredService<ISnackbar>().ShownSnackbars);
    }

    [Fact]
    public async Task A_slow_load_of_an_earlier_version_does_not_overwrite_the_later_one()
    {
        Seed shown = await SeedAsync();
        Seed slow = await SeedAsync();
        Seed latest = await SeedAsync();
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        var held = new HoldingDispatcher(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
        await using LivePage page = await LivePage.OpenAsync(scope, shown.Firmware, null, held);

        // The route moves to a version whose load is slow, then on to another whose load is quick.
        held.Arm();
        Task slowLoad = page.SetIdAsync(slow.Firmware);
        await held.Held;
        await page.SetIdAsync(latest.Firmware);
        Assert.Contains(latest.ModelName, page.Html(), StringComparison.Ordinal);

        // The slow load ends last and shows nothing.
        held.Release();
        await held.Finished;
        await slowLoad;
        string html = page.Html();

        Assert.Contains(latest.ModelName, html, StringComparison.Ordinal);
        Assert.DoesNotContain(slow.ModelName, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_makes_an_empty_list_the_page_then_shows()
    {
        Seed seed = await SeedAsync();
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await using LivePage page = await LivePage.OpenAsync(scope, seed.Firmware, null);
        Assert.Contains("data-command=\"create-list\"", page.Html(), StringComparison.Ordinal);

        await page.InvokeAsync(host => host.CreateAsync());

        Assert.Empty((await LoadAsync(dispatcher, seed.Firmware)).Value.Objects);
        string html = page.Html();
        Assert.Contains("data-command=\"add-object\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-command=\"create-list\"", html, StringComparison.Ordinal);
    }

    // What the command itself says about the field, sent as the dialog sends it.
    private static async Task<string> RefusalAsync(
        ISerginDispatcher dispatcher, Guid firmware, RowVersion version, int classId, string obis, int objectVersion, string property)
    {
        ErrorOr<Versioned<AddFirmwareObjectCommandResponse>> refused = await dispatcher.SendVersionedAsync(
            new AddFirmwareObjectCommand(new FirmwareVersionReference(firmware), classId, obis, objectVersion), version);
        Error error = Assert.Single(refused.Errors);
        Assert.Equal(property, error.Code);
        Assert.Equal(ErrorType.Validation, error.Type);

        return error.Description;
    }

    private static async Task<Versioned<FirmwareObjectListResponse>> LoadAsync(ISerginDispatcher dispatcher, Guid firmware)
    {
        ErrorOr<Versioned<FirmwareObjectListResponse>> loaded = await dispatcher.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(new FirmwareVersionReference(firmware)));
        Assert.False(loaded.IsError);

        return loaded.Value;
    }

    /// <summary>The page in a renderer of its own, handing the test the instance and what it shows.</summary>
    private sealed class LivePage : IAsyncDisposable
    {
        private readonly HtmlRenderer renderer;
        private readonly HtmlRootComponent root;
        private readonly Host host;

        private LivePage(HtmlRenderer renderer, HtmlRootComponent root, Host host)
        {
            this.renderer = renderer;
            this.root = root;
            this.host = host;
        }

        public static async Task<LivePage> OpenAsync(AsyncServiceScope scope, Guid firmware, IDialogService? dialogs, ISerginDispatcher? dispatcher = null)
        {
            ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
                .Initialize("http://localhost/", $"http://localhost/dc/firmware-versions/{firmware}/objects");
            var renderer = new HtmlRenderer(new Wrapped(scope.ServiceProvider, dialogs, dispatcher), scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
            Host? captured = null;
            HtmlRootComponent root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<Host>(
                ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [nameof(Host.Firmware)] = firmware,
                    [nameof(Host.Capture)] = (Action<Host>)(instance => captured = instance),
                })));

            return new LivePage(renderer, root, captured!);
        }

        /// <summary>The route's id changes to <paramref name="firmware"/>, as following a link to another version does; ends with its load.</summary>
        public Task SetIdAsync(Guid firmware) => renderer.Dispatcher.InvokeAsync(() => host.Page.SetParametersAsync(
            ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(FirmwareObjectListPage.Id)] = firmware })));

        /// <summary>Disposes the page alone, as a circuit that dies does.</summary>
        public Task DisposePageAsync() => renderer.Dispatcher.InvokeAsync(host.Page.Dispose);

        public Task InvokeAsync(Func<FirmwareObjectListPage, Task> act) => renderer.Dispatcher.InvokeAsync(() => act(host.Page));

        public string Html() => WebUtility.HtmlDecode(renderer.Dispatcher.InvokeAsync(root.ToHtmlString).GetAwaiter().GetResult());

        public ValueTask DisposeAsync() => renderer.DisposeAsync();

        private sealed class Host : ComponentBase
        {
            public FirmwareObjectListPage Page { get; private set; } = default!;

            [Parameter]
            public Guid Firmware { get; set; }

            [Parameter]
            public Action<Host> Capture { get; set; } = default!;

            protected override void OnInitialized() => Capture(this);

            protected override void BuildRenderTree(RenderTreeBuilder builder)
            {
                builder.OpenComponent<MudPopoverProvider>(0);
                builder.CloseComponent();
                builder.OpenComponent<FirmwareObjectListPage>(1);
                builder.AddComponentParameter(2, nameof(FirmwareObjectListPage.Id), Firmware);
                builder.AddComponentReferenceCapture(3, instance => Page = (FirmwareObjectListPage)instance);
                builder.CloseComponent();
            }
        }
    }

    /// <summary>The dialog provider and the dialog it shows, in a renderer of its own.</summary>
    private sealed class DialogHost : IAsyncDisposable
    {
        private readonly HtmlRenderer renderer;
        private readonly HtmlRootComponent root;
        private readonly IDialogService dialogs;

        private DialogHost(HtmlRenderer renderer, HtmlRootComponent root, IDialogService dialogs)
        {
            this.renderer = renderer;
            this.root = root;
            this.dialogs = dialogs;
        }

        /// <summary>Runs on the renderer's dispatcher.</summary>
        public Dispatcher RenderAsync => renderer.Dispatcher;

        public static async Task<DialogHost> OpenAsync(AsyncServiceScope scope)
        {
            ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
                .Initialize("http://localhost/", "http://localhost/dc/firmware-versions");
            var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
            HtmlRootComponent root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<Providers>(ParameterView.Empty));

            return new DialogHost(renderer, root, scope.ServiceProvider.GetRequiredService<IDialogService>());
        }

        public Task<IDialogReference> ShowAsync(Guid firmware, CosemObjectRow? existing, RowVersion version) =>
            dialogs.ShowAsync<FirmwareObjectDialog>(
                "Dialog",
                new DialogParameters<FirmwareObjectDialog>
                {
                    { dialog => dialog.FirmwareVersionId, firmware },
                    { dialog => dialog.Existing, existing },
                    { dialog => dialog.Version, version },
                });

        /// <summary>Renders the dialog again: a handler called directly does not do it as a button's click does.</summary>
        public static void Refresh(FirmwareObjectDialog dialog) =>
            typeof(ComponentBase).GetMethod("StateHasChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(dialog, null);

        public string Html() => WebUtility.HtmlDecode(root.ToHtmlString());

        public ValueTask DisposeAsync() => renderer.DisposeAsync();

        private sealed class Providers : ComponentBase
        {
            protected override void BuildRenderTree(RenderTreeBuilder builder)
            {
                builder.OpenComponent<MudPopoverProvider>(0);
                builder.CloseComponent();
                builder.OpenComponent<MudDialogProvider>(1);
                builder.CloseComponent();
            }
        }
    }

    private sealed class Wrapped(IServiceProvider inner, IDialogService? dialogs, ISerginDispatcher? dispatcher) : IServiceProvider
    {
        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IDialogService) && dialogs is not null)
            {
                return dialogs;
            }

            return serviceType == typeof(ISerginDispatcher) && dispatcher is not null ? dispatcher : inner.GetService(serviceType);
        }
    }

    /// <summary>The page's dispatcher, which can hold the next header read of the page until released.</summary>
    private sealed class HoldingDispatcher(ISerginDispatcher inner) : ISerginDispatcher
    {
        private readonly TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int armed;

        public Task Held => held.Task;

        public Task Finished => finished.Task;

        public void Arm() => Volatile.Write(ref armed, 1);

        public void Release() => released.TrySetResult();

        public async Task<ErrorOr<TResponse>> SendAsync<TResponse>(IRequest<ErrorOr<TResponse>> request, CancellationToken cancellationToken = default)
        {
            if (request is GetFirmwareObjectListHeaderQueryCommand && Interlocked.CompareExchange(ref armed, 0, 1) == 1)
            {
                held.TrySetResult();
                await released.Task;
                ErrorOr<TResponse> answer = await inner.SendAsync(request, cancellationToken);
                finished.TrySetResult();

                return answer;
            }

            return await inner.SendAsync(request, cancellationToken);
        }

        public Task<ErrorOr<Versioned<TResponse>>> SendVersionedAsync<TResponse>(
            IRequest<ErrorOr<TResponse>> request, RowVersion? expected = null, CancellationToken cancellationToken = default) =>
            inner.SendVersionedAsync(request, expected, cancellationToken);
    }

    private sealed record Seed(Guid Firmware, Guid Model, Guid Manufacturer, string ModelName);

    /// <summary>A live firmware copy named <see cref="Version"/> on a model the copy names.</summary>
    private async Task<Seed> SeedAsync()
    {
        var seed = new Seed(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), $"model-{Guid.CreateVersion7():N}");
        await ExecuteAsync(
            "INSERT INTO dc.device_model (device_model_id, name, manufacturer_id, source_occurred_at_utc) VALUES (@Model, @ModelName, @Manufacturer, now());",
            seed);
        await ExecuteAsync(
            "INSERT INTO dc.firmware_version (firmware_version_id, device_model_id, version, source_occurred_at_utc) VALUES (@Firmware, @Model, @Version, now());",
            new { seed.Firmware, seed.Model, Version });

        return seed;
    }

    private async Task InsertAsync(FirmwareObjectList list, params CosemObjectRow[] rows)
    {
        foreach (CosemObjectRow row in rows)
        {
            Assert.True(list.Add(row));
        }

        using IServiceScope scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IFirmwareObjectListRepository>().Insert(list);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    /// <summary>A device profile expecting <paramref name="firmware"/> whose meter listed <paramref name="listed"/>.</summary>
    private async Task ExpectingDeviceAsync(Guid firmware, params CosemObjectRow[] listed)
    {
        Guid profile;
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            var opened = DeviceProfile.Open(
                new DeviceReference(Guid.CreateVersion7()),
                deviceModelId: null,
                new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()),
                new FirmwareVersionReference(firmware),
                DateTime.UtcNow);
            scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(opened);
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
            profile = opened.Id.Value;
        }

        if (listed.Length == 0)
        {
            return;
        }

        await ExecuteAsync(
            "INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count) VALUES (@profile, now(), @count);",
            new { profile, count = listed.Length });

        foreach (CosemObjectRow row in listed)
        {
            await ExecuteAsync(
                """
                INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
                VALUES (@profile, @classId, @version, @obis, '[]'::jsonb, '[]'::jsonb, now());
                """,
                new { profile, classId = (int)row.ClassId, version = (short)row.Version, obis = row.Obis });
        }
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Dapper.SqlMapper.ExecuteAsync(connection, sql, parameters);
    }

    /// <summary>The page, rendered for <paramref name="caller"/> (the development user when none).</summary>
    private async Task<string> GetAsync(Guid firmware, IUserContext? caller = null)
    {
        await using WebApplicationFactory<Program> host = caller is null
            ? factory.WithWebHostBuilder(_ => { })
            : factory.WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services => services.AddSingleton<IUserContextFactory>(new FixedUserContextFactory(caller))));

        using HttpClient client = host.CreateClient();
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/dc/firmware-versions/{firmware}/objects", UriKind.Relative));
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"The page answered {response.StatusCode}.");

        return html;
    }

    private sealed class FixedUserContextFactory(IUserContext caller) : IUserContextFactory
    {
        public IUserContext CreateUserContext() => caller;
    }
}
