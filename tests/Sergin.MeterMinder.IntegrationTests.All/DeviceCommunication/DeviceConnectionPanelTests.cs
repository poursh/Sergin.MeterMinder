using System.Data.Common;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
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
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetFirmwareConnection;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetByDevice;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The Connection panel the Connector adds to DeviceManagement's device page: what it shows (effective values and where they
/// come from, the pending reason, the not-opened and not-permitted states), what it hides (keys, actions without their right,
/// the whole panel without the read right anywhere) and the version Set keys is sent at.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceConnectionPanelTests(SerginWebApiFactory<Program> factory)
{
    private const string ModelKeyA = "A0A1A2A3A4A5A6A7A8A9AAABACADAEAF";
    private const string ModelKeyB = "B0B1B2B3B4B5B6B7B8B9BABBBCBDBEBF";
    private const string ModelKeyC = "C0C1C2C3C4C5C6C7C8C9CACBCCCDCECF";
    private const string OwnKey = "D0D1D2D3D4D5D6D7D8D9DADBDCDDDEDF";

    [Fact]
    public async Task Device_page_shows_connection_panel_with_effective_values()
    {
        string name = DeviceProfileCommandTests.UniqueFid2Name();
        (_, Guid device) = await OpenOnModelAsync(name, Fid2Standard.StandardCode, encryptionDefault: ModelKeyA);

        string html = await GetDeviceAsync(device);

        Assert.Contains("Connection", html, StringComparison.Ordinal);
        Assert.Contains("From Device Communication", html, StringComparison.Ordinal);
        Assert.Contains(name, html, StringComparison.Ordinal);
        Assert.Contains("From model", html, StringComparison.Ordinal);
        Assert.Contains("Edit connection", html, StringComparison.Ordinal);
        Assert.Contains("Set keys", html, StringComparison.Ordinal);
        Assert.Contains("History", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pending_profile_shows_reason()
    {
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(AuthorizationScope.RootId);

        string html = await GetDeviceAsync(device);

        Assert.Contains("From Device Communication", html, StringComparison.Ordinal);
        Assert.Contains("Pending", html, StringComparison.Ordinal);
        Assert.Contains("No name", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Device_without_profile_shows_not_opened()
    {
        Guid device = await new DeviceProfileCommandTests(factory).ReachableDeviceAsync();

        string html = await GetDeviceAsync(device);

        Assert.Contains("Communication profile not opened yet", html, StringComparison.Ordinal);
        Assert.DoesNotContain("DeviceProfiles.NotOpened", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_without_dc_read_sees_no_panel()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        string html = await GetDeviceAsync(device, caller);

        Assert.DoesNotContain("From Device Communication", html, StringComparison.Ordinal);
        Assert.DoesNotContain("You may not see communication settings", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_with_dc_read_only_on_other_scope_sees_not_permitted()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid role = await tree.CreateRoleAsync(
            tree.South, $"panel-{Guid.CreateVersion7():N}"[..20], inheritable: true, DeviceProfilePermissions.Read.Permission);
        Assert.False((await tree.AssignAsync(caller.Id.Value, role, tree.South, includeSubtree: true)).IsError);

        string html = await GetDeviceAsync(device, caller);

        Assert.Contains("You may not see communication settings in this scope.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("DeviceProfiles.NotPermittedOnScope", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Edit connection", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Actions_hidden_without_their_permission()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);

        string html = await GetDeviceAsync(device, caller);

        Assert.Contains("From Device Communication", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Edit connection", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Set keys", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Clear connection profile", html, StringComparison.Ordinal);
        Assert.Contains("History", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_key_hex_in_markup()
    {
        (Guid profile, Guid device) = await OpenOnModelAsync(
            DeviceProfileCommandTests.UniqueFid2Name(), Fid2Standard.StandardCode, ModelKeyA, ModelKeyB, ModelKeyC);
        await new DeviceProfileCommandTests(factory).SetKeysAsync(profile, OwnKey, null, null);

        string html = await GetDeviceAsync(device);

        Assert.Contains("From Device Communication", html, StringComparison.Ordinal);
        foreach (string key in new[] { ModelKeyA, ModelKeyB, ModelKeyC, OwnKey })
        {
            Assert.DoesNotContain(key, html, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Connection_from_the_models_firmware_override_says_from_firmware_version()
    {
        var model = Guid.CreateVersion7();
        var firmware = Guid.CreateVersion7();
        (Guid profile, Guid device) = await OpenOnModelAsync(
            DeviceProfileCommandTests.UniqueFid2Name(), Fid2Standard.StandardCode, onModel: model, expectedFirmware: firmware);
        await DeliverFirmwareAsync(model, firmware, "1.2.0");
        string connection = await SetFirmwareConnectionAsync(model, firmware);

        string html = await GetDeviceAsync(device);

        Assert.Contains("From firmware 1.2.0", html, StringComparison.Ordinal);
        Assert.Contains(connection, html, StringComparison.Ordinal);
        Assert.Contains("1.2.0", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Not copied yet", html, StringComparison.Ordinal);
        Assert.NotEqual(Guid.Empty, profile);
    }

    [Fact]
    public async Task Expected_firmware_without_a_copy_says_not_copied_yet()
    {
        (_, Guid device) = await OpenOnModelAsync(
            DeviceProfileCommandTests.UniqueFid2Name(), Fid2Standard.StandardCode, expectedFirmware: Guid.CreateVersion7());

        string html = await GetDeviceAsync(device);

        Assert.Contains("Not copied yet", html, StringComparison.Ordinal);
        Assert.DoesNotContain("From firmware", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Firmware_strip_shows_the_reported_text_or_not_read_yet()
    {
        (_, Guid read) = await OpenOnModelAsync(
            DeviceProfileCommandTests.UniqueFid2Name(), Fid2Standard.StandardCode, reported: "FW-9.9.9");
        (_, Guid unread) = await OpenOnModelAsync(DeviceProfileCommandTests.UniqueFid2Name(), Fid2Standard.StandardCode);

        string readHtml = await GetDeviceAsync(read);
        string unreadHtml = await GetDeviceAsync(unread);

        Assert.Contains("FW-9.9.9", readHtml, StringComparison.Ordinal);
        Assert.Contains("read ", readHtml, StringComparison.Ordinal);
        Assert.Contains("None expected", unreadHtml, StringComparison.Ordinal);
        Assert.Contains("Not read yet", unreadHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Read_now_needs_cosem_read_on_the_devices_scope()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller without = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);
        TestCaller with = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission, DeviceProfilePermissions.CosemRead.Permission);

        string withoutHtml = await GetDeviceAsync(device, without);
        string withHtml = await GetDeviceAsync(device, with);

        Assert.Contains("From Device Communication", withoutHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("Read now", withoutHtml, StringComparison.Ordinal);
        Assert.Contains("Read now", withHtml, StringComparison.Ordinal);
    }

    // No meter is connected in this host: the run ends failed with Cosem.NotConnected, which the panel follows to its end, says in
    // a snackbar, and then reads the profile again (the button is back).
    [Fact]
    public async Task Read_now_follows_the_run_to_its_end_and_says_why_it_failed()
    {
        (_, Guid device) = await new CosemCommandValidationTests(factory).ReadyProfileAsync();

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/dm/devices/{device}");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        ISnackbar snackbar = scope.ServiceProvider.GetRequiredService<ISnackbar>();

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            DeviceConnectionPanel? panel = null;
            await renderer.RenderComponentAsync<PanelHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [nameof(PanelHost.Device)] = device,
                    [nameof(PanelHost.Capture)] = (Action<DeviceConnectionPanel>)(instance => panel = instance),
                }));
            Assert.NotNull(panel);

            await panel.ReadNowAsync().WaitAsync(TimeSpan.FromSeconds(90));

            Assert.Contains(snackbar.ShownSnackbars, shown => shown.Severity == Severity.Warning);
        });
    }

    // Nothing claims the request here, so its run is still under way at the limit, as behind a busy gateway.
    [Fact]
    public async Task Read_now_says_that_a_read_it_no_longer_follows_goes_on()
    {
        (_, Guid device) = await new CosemCommandValidationTests(factory).ReadyProfileAsync();

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/dm/devices/{device}");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        ISnackbar snackbar = scope.ServiceProvider.GetRequiredService<ISnackbar>();

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            DeviceConnectionPanel? panel = null;
            await renderer.RenderComponentAsync<PanelHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [nameof(PanelHost.Device)] = device,
                    [nameof(PanelHost.Capture)] = (Action<DeviceConnectionPanel>)(instance => panel = instance),
                }));
            Assert.NotNull(panel);
            panel.ReadLimit = TimeSpan.FromSeconds(1);

            await panel.ReadNowAsync().WaitAsync(TimeSpan.FromSeconds(30));

            Snackbar shown = Assert.Single(snackbar.ShownSnackbars);
            Assert.Equal(Severity.Info, shown.Severity);
            Assert.Contains("continues in the background", shown.Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Set_keys_from_panel_passes_loaded_version()
    {
        (Guid profile, Guid device) = await OpenOnModelAsync(DeviceProfileCommandTests.UniqueFid2Name(), Fid2Standard.StandardCode);
        var commands = new DeviceProfileCommandTests(factory);
        await commands.SetKeysAsync(profile, DeviceProfileCommandTests.KeyA, null, null);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/dm/devices/{device}");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            DeviceConnectionPanel? panel = null;
            await renderer.RenderComponentAsync<PanelHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [nameof(PanelHost.Device)] = device,
                    [nameof(PanelHost.Capture)] = (Action<DeviceConnectionPanel>)(instance => panel = instance),
                }));

            Assert.NotNull(panel);
            ErrorOr<Versioned<DeviceProfileQueryResponse>> loaded = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
                .SendVersionedAsync(new GetDeviceProfileByDeviceIdQueryCommand(device));
            Assert.Equal(loaded.Value.Version, panel.LoadedVersion);

            // Something else (a push, another operator) moves the record after the panel loaded it.
            await commands.SetKeysAsync(profile, DeviceProfileCommandTests.KeyB, null, null);

            IDialogReference reference = await scope.ServiceProvider.GetRequiredService<IDialogService>()
                .ShowAsync<SetKeysDialog>("Set keys", panel.SetKeysParameters());
            var dialog = (SetKeysDialog)reference.Dialog!;
            typeof(SetKeysDialog).GetField("encryption", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(dialog, DeviceProfileCommandTests.KeyC);

            await dialog.SaveAsync();

            Assert.False(reference.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.NotEqual(panel.LoadedVersion, dialog.HeldVersion);

            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(Convert.FromHexString(DeviceProfileCommandTests.KeyC), stored.EncryptionKey!.Value);
    }

    [Fact]
    public async Task Edit_dialog_keeps_input_on_stale_version_then_saves()
    {
        (Guid profile, Guid device) = await OpenOnModelAsync(DeviceProfileCommandTests.UniqueFid2Name(), Fid2Standard.StandardCode);
        string newName = DeviceProfileCommandTests.UniqueFid2Name();
        var commands = new DeviceProfileCommandTests(factory);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/dm/devices/{device}");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            DeviceConnectionPanel? panel = null;
            await renderer.RenderComponentAsync<PanelHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [nameof(PanelHost.Device)] = device,
                    [nameof(PanelHost.Capture)] = (Action<DeviceConnectionPanel>)(instance => panel = instance),
                }));
            Assert.NotNull(panel);

            // Something else (a push, another operator) moves the record after the panel loaded it.
            await commands.SetKeysAsync(profile, DeviceProfileCommandTests.KeyA, null, null);

            IDialogReference reference = await scope.ServiceProvider.GetRequiredService<IDialogService>()
                .ShowAsync<EditDeviceConnectionDialog>("Edit connection", panel.EditParameters());
            var dialog = (EditDeviceConnectionDialog)reference.Dialog!;
            typeof(EditDeviceConnectionDialog).GetField("name", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(dialog, newName);

            await dialog.SaveAsync();

            Assert.False(reference.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.NotEqual(panel.LoadedVersion, dialog.HeldVersion);
            Assert.Equal(newName, (string?)typeof(EditDeviceConnectionDialog).GetField("name", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(dialog));

            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(newName, stored.LogicalDeviceName?.Value);
    }

    // The name's help text is the one of the device's own standard, never another's.
    [Theory]
    [InlineData("generic", "1 to 16 printable ASCII characters.", "Three letters, then 13 digits")]
    [InlineData("fid2", "Three letters, then 13 digits, such as SRG0010712345678.", "1 to 16 printable ASCII characters.")]
    public async Task Edit_dialog_describes_the_name_of_the_devices_standard(string standard, string shown, string absent)
    {
        (Guid profile, _) = await OpenOnModelAsync(DeviceProfileCommandTests.UniqueFid2Name(), new DeviceStandardCode(standard));

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ErrorOr<Versioned<DeviceProfileQueryResponse>> loaded = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(profile)));
        Assert.False(loaded.IsError);
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", "http://localhost/");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync<DialogProviderHost>(ParameterView.Empty);
            await scope.ServiceProvider.GetRequiredService<IDialogService>().ShowAsync<EditDeviceConnectionDialog>(
                "Edit connection",
                new DialogParameters<EditDeviceConnectionDialog>
                {
                    { dialog => dialog.Record, loaded.Value.Value },
                    { dialog => dialog.Version, loaded.Value.Version },
                });

            Assert.Contains(shown, root.ToHtmlString(), StringComparison.Ordinal);
            Assert.DoesNotContain(absent, root.ToHtmlString(), StringComparison.Ordinal);
        });
    }

    // The caller's right was on the device's scope when the panel loaded and is not any more: Save is refused and the dialog says
    // so and stays open, instead of closing or failing silently.
    [Fact]
    public async Task Edit_and_set_keys_dialogs_report_a_refusal_no_field_shows()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        ErrorOr<Versioned<DeviceProfileQueryResponse>> loaded;

        await using (AsyncServiceScope loading = factory.Services.CreateAsyncScope())
        {
            loaded = await loading.ServiceProvider.GetRequiredService<ISerginDispatcher>()
                .SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(profile)));
        }

        Assert.False(loaded.IsError);

        // Update and keys rights only on another scope, so on the device's scope there are none.
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid elsewhere = await tree.CreateRoleAsync(
            tree.South,
            $"dialog-{Guid.CreateVersion7():N}"[..20],
            inheritable: true,
            DeviceProfilePermissions.Update.Permission,
            DeviceProfilePermissions.Keys.Permission);
        Assert.False((await tree.AssignAsync(caller.Id.Value, elsewhere, tree.South, includeSubtree: true)).IsError);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(tree.North);
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", "http://localhost/dm/devices");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        ISnackbar snackbar = scope.ServiceProvider.GetRequiredService<ISnackbar>();
        string refusal = DeviceProfileTexts.ProfileNotPermittedOnScope.Detail.Default;

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.RenderComponentAsync<DialogProviderHost>(ParameterView.Empty);
            IDialogService dialogs = scope.ServiceProvider.GetRequiredService<IDialogService>();

            IDialogReference edit = await dialogs.ShowAsync<EditDeviceConnectionDialog>(
                "Edit connection",
                new DialogParameters<EditDeviceConnectionDialog>
                {
                    { dialog => dialog.Record, loaded.Value.Value },
                    { dialog => dialog.Version, loaded.Value.Version },
                });
            await ((EditDeviceConnectionDialog)edit.Dialog!).SaveAsync();

            Assert.False(edit.Result.IsCompleted, "a refused save keeps the dialog open");
            Assert.Contains(snackbar.ShownSnackbars, shown => shown.Message == refusal);

            snackbar.Clear();

            IDialogReference keys = await dialogs.ShowAsync<SetKeysDialog>(
                "Set keys",
                new DialogParameters<SetKeysDialog>
                {
                    { dialog => dialog.Id, profile },
                    { dialog => dialog.Version, loaded.Value.Version },
                });
            await ((SetKeysDialog)keys.Dialog!).SaveAsync();

            Assert.False(keys.Result.IsCompleted, "a refused save keeps the dialog open");
            Assert.Contains(snackbar.ShownSnackbars, shown => shown.Message == refusal);
        });
    }

    [Theory]
    [InlineData(ObjectListState.NoFirmwareList, "No firmware list", null)]
    [InlineData(ObjectListState.NotDiscovered, "Not discovered", null)]
    [InlineData(ObjectListState.Matches, "Matches", "success")]
    [InlineData(ObjectListState.Differs, "Differs", "warning")]
    public async Task Device_panel_shows_the_state_chip(ObjectListState state, string text, string? color)
    {
        Guid device = await DeviceInStateAsync(state);

        string html = await GetDeviceAsync(device);

        string chip = ChipOf(html);
        Assert.Contains($"data-object-list-state=\"{state}\"", chip, StringComparison.Ordinal);
        Assert.Contains("Object list", html, StringComparison.Ordinal);
        Assert.Contains(text, html[html.IndexOf(chip, StringComparison.Ordinal)..], StringComparison.Ordinal);

        Assert.Contains($"mud-chip-color-{color ?? "default"}", chip, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chip_links_to_cosem_only_with_cosem_read()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller withCosem = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission, DeviceProfilePermissions.CosemRead.Permission);
        TestCaller without = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);

        string linked = ChipOf(await GetDeviceAsync(device, withCosem));
        string plain = ChipOf(await GetDeviceAsync(device, without));

        Assert.Contains($"href=\"/dc/devices/{device}/cosem\"", linked, StringComparison.Ordinal);
        Assert.DoesNotContain("href=", plain, StringComparison.Ordinal);
        Assert.Contains("data-object-list-state=\"NoFirmwareList\"", plain, StringComparison.Ordinal);
    }

    // The chip's own opening tag: the page carries other links to the COSEM page.
    private static string ChipOf(string html)
    {
        int at = html.IndexOf("data-object-list-state=", StringComparison.Ordinal);
        Assert.True(at >= 0, "The panel shows no object list chip.");

        return html[html.LastIndexOf('<', at)..(html.IndexOf('>', at) + 1)];
    }

    /// <summary>A device on a model of its own, expecting a live firmware version, in <paramref name="state"/>.</summary>
    private async Task<Guid> DeviceInStateAsync(ObjectListState state)
    {
        var model = Guid.CreateVersion7();
        var firmware = Guid.CreateVersion7();
        (Guid profile, Guid device) = await OpenOnModelAsync(
            DeviceProfileCommandTests.UniqueFid2Name(), Fid2Standard.StandardCode, onModel: model, expectedFirmware: firmware);
        await DeliverFirmwareAsync(model, firmware, "1.2.0");
        CosemObjectRow clock = new(8, "0-0:1.0.0.255", 0);

        if (state != ObjectListState.NoFirmwareList)
        {
            using IServiceScope scope = factory.Services.CreateScope();
            var list = FirmwareObjectList.CreateEmpty(new FirmwareVersionReference(firmware));
            Assert.True(list.Add(clock));
            scope.ServiceProvider.GetRequiredService<IFirmwareObjectListRepository>().Insert(list);
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        }

        if (state is ObjectListState.Matches or ObjectListState.Differs)
        {
            CosemObjectRow listed = state == ObjectListState.Matches ? clock : new CosemObjectRow(3, "1-0:1.8.0.255", 0);
            using IServiceScope scope = factory.Services.CreateScope();
            using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
            await Dapper.SqlMapper.ExecuteAsync(
                connection, "INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count) VALUES (@profile, now(), 1);", new { profile });
            await Dapper.SqlMapper.ExecuteAsync(
                connection,
                """
                INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
                VALUES (@profile, @classId, @version, @obis, '[]'::jsonb, '[]'::jsonb, now());
                """,
                new { profile, classId = (int)listed.ClassId, version = (short)listed.Version, obis = listed.Obis });
        }

        return device;
    }

    /// <summary>A model profile with the given default keys and a device profile on it for a device the development user reaches.</summary>
    private async Task<(Guid Profile, Guid Device)> OpenOnModelAsync(
        string? name,
        DeviceStandardCode standard,
        string? encryptionDefault = null,
        string? authenticationDefault = null,
        string? masterDefault = null,
        Guid? onModel = null,
        Guid? expectedFirmware = null,
        string? reported = null)
    {
        Guid device = await new DeviceProfileCommandTests(factory).ReachableDeviceAsync();

        using IServiceScope scope = factory.Services.CreateScope();
        var modelId = new DeviceModelReference(onModel ?? Guid.CreateVersion7());
        var model = DeviceModelProfile.Open(modelId, standard);
        model.SetDefaultKeys(KeyOf(encryptionDefault), KeyOf(authenticationDefault), KeyOf(masterDefault));
        scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(model);
        var profile = DeviceProfile.Open(
            new DeviceReference(device),
            modelId,
            name is null ? null : new LogicalDeviceName(name),
            expectedFirmware is { } expected ? new FirmwareVersionReference(expected) : null,
            expectedFirmware is null ? null : DateTime.UtcNow);

        if (reported is not null)
        {
            profile.ReportFirmware(reported, DateTime.UtcNow);
        }

        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return (profile.Id.Value, device);
    }

    // The copy of DeviceManagement's version, as its event brings it.
    private async Task DeliverFirmwareAsync(Guid model, Guid firmware, string version)
        => await new DeviceManagementCopyTests(factory).DeliverAsync(
            "dm.firmware-version.added.v1",
            new FirmwareVersionAddedIntegrationEvent(Guid.CreateVersion7(), DateTime.UtcNow.AddMinutes(-5), firmware, model, version));

    // Names a new connection profile for the firmware on the model's profile; returns the connection profile's name.
    private async Task<string> SetFirmwareConnectionAsync(Guid model, Guid firmware)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string name = $"fw-profile-{Guid.CreateVersion7()}";
        ErrorOr<CreateConnectionProfileCommandResponse> created = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
            new ConnectionProfileName(name), new ClientSap((ushort)RandomNumberGenerator.GetInt32(1000, 60000)), new ClientSystemTitle("SRGHES01"),
            new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), false));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        IDeviceModelProfileRepository models = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
        DeviceModelProfile profile = await models.GetByModelAsync(new DeviceModelReference(model)) ?? throw new InvalidOperationException("no profile");
        ErrorOr<Versioned<DeviceModelProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceModelProfileByIdQueryCommand(profile.Id));
        Assert.False(loaded.IsError);
        ErrorOr<Versioned<SetFirmwareConnectionCommandResponse>> set = await dispatcher.SendVersionedAsync(
            new SetFirmwareConnectionCommand(profile.Id, new FirmwareVersionReference(firmware), new ConnectionProfileId(created.Value.Id)),
            loaded.Value.Version);
        Assert.False(set.IsError, set.IsError ? set.FirstError.Description : string.Empty);

        return name;
    }

    private static DeviceKey? KeyOf(string? hex) => hex is null ? null : new DeviceKey(Convert.FromHexString(hex));

    /// <summary>DeviceManagement's device page, rendered for <paramref name="caller"/> (the development user when none).</summary>
    private async Task<string> GetDeviceAsync(Guid device, IUserContext? caller = null)
    {
        await using WebApplicationFactory<Program> host = caller is null
            ? factory.WithWebHostBuilder(_ => { })
            : factory.WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services => services.AddSingleton<IUserContextFactory>(new FixedUserContextFactory(caller))));

        using HttpClient client = host.CreateClient();
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/dm/devices/{device}", UriKind.Relative));
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"The device page answered {response.StatusCode}.");

        return html;
    }

    private sealed class FixedUserContextFactory(IUserContext caller) : IUserContextFactory
    {
        public IUserContext CreateUserContext() => caller;
    }

    private sealed class DialogProviderHost : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<MudDialogProvider>(1);
            builder.CloseComponent();
        }
    }

    /// <summary>The panel under the providers it renders into, handing the test the instance.</summary>
    private sealed class PanelHost : ComponentBase
    {
        [Parameter]
        public Guid Device { get; set; }

        [Parameter]
        public Action<DeviceConnectionPanel> Capture { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<MudDialogProvider>(1);
            builder.CloseComponent();
            builder.OpenComponent<DeviceConnectionPanel>(2);
            builder.AddComponentParameter(3, nameof(DeviceConnectionPanel.Context), new SerginDetailPanelContext(Device, null, 0));
            builder.AddComponentReferenceCapture(4, instance => Capture((DeviceConnectionPanel)instance));
            builder.CloseComponent();
        }
    }
}
