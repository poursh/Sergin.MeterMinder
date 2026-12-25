using System.Net;
using System.Reflection;
using ErrorOr;
using MediatR;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.RegisterUnderGateway;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.UnregisterFromGateway;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.MeterMinder.IntegrationTests.All.Lists;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceManagement;

/// <summary>
/// The gateway panels on a device's page: a gateway lists its meters, a meter names its gateway, and the two dialogs that
/// register and unregister warn that the gateway itself is not told. No action without the right to update devices.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class GatewayPanelsTests(SerginWebApiFactory<Program> factory)
{
    private const string MetersPanel = "dm-gateway-meters-panel";
    private const string GatewayPanel = "dm-device-gateway-panel";

    private const string RegisterWarning =
        "This changes the record in MeterMinder only. The DCU is not told. Make sure the DCU itself is set up to serve this meter. "
        + "Then enter the meter's address in its Connection panel.";

    private const string UnregisterWarning =
        "This changes the record in MeterMinder only. The DCU is not told and may still serve this meter. "
        + "The address in the Connection panel is cleared.";

    [Fact]
    public async Task Gateway_page_lists_its_meters()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Assert.Contains("No meters are registered under this gateway/DCU yet.", await GetDeviceAsync(gateway), StringComparison.Ordinal);

        Guid first = await DeviceAsync(catalog, "first", catalog.MeterModel);
        Guid second = await DeviceAsync(catalog, "second", catalog.MeterModel);
        await DeviceAsync(catalog, "free", catalog.MeterModel);
        await RegisterAsync(first, gateway);
        await RegisterAsync(second, gateway);

        string html = await GetDeviceAsync(gateway);

        Assert.Contains(MetersPanel, html, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayPanel, html, StringComparison.Ordinal);
        Assert.Contains("Meters (2)", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/dm/devices/{first}\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/dm/devices/{second}\"", html, StringComparison.Ordinal);
        Assert.Contains(catalog.IdText("first"), html, StringComparison.Ordinal);
        Assert.Contains($"meter-{catalog.Marker}", html, StringComparison.Ordinal);
        Assert.DoesNotContain(catalog.IdText("free"), html, StringComparison.Ordinal);
        Assert.Contains("Register meters", html, StringComparison.Ordinal);
        Assert.Contains($"aria-label=\"Unregister {catalog.IdText("first")}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("you cannot see from here", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gateway_page_says_how_many_are_in_other_scopes()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel, tree.North);
        await RegisterAsync(await DeviceAsync(catalog, "far", catalog.MeterModel, tree.South), gateway);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        string one = await GetDeviceAsync(gateway, caller);

        Assert.Contains("Meters (0)", one, StringComparison.Ordinal);
        Assert.Contains("No meters of this gateway/DCU can be seen from here.", one, StringComparison.Ordinal);
        Assert.Contains("1 more meter is in a scope you cannot see from here.", one, StringComparison.Ordinal);
        Assert.DoesNotContain(catalog.IdText("far"), one, StringComparison.Ordinal);

        await RegisterAsync(await DeviceAsync(catalog, "farther", catalog.MeterModel, tree.South), gateway);
        await RegisterAsync(await DeviceAsync(catalog, "near", catalog.MeterModel, tree.Feeder1), gateway);

        string two = await GetDeviceAsync(gateway, caller);

        Assert.Contains("Meters (1)", two, StringComparison.Ordinal);
        Assert.Contains(catalog.IdText("near"), two, StringComparison.Ordinal);
        Assert.Contains("2 more meters are in scopes you cannot see from here.", two, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Meter_page_links_to_its_gateway()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);

        string direct = await GetDeviceAsync(meter);

        Assert.Contains("This meter connects directly.", direct, StringComparison.Ordinal);
        Assert.Contains("Register under a gateway/DCU", direct, StringComparison.Ordinal);

        await RegisterAsync(meter, gateway);
        string html = await GetDeviceAsync(meter);

        Assert.Contains("This meter is reached through this gateway/DCU:", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/dm/devices/{gateway}\"", html, StringComparison.Ordinal);
        Assert.Contains(catalog.IdText("gateway"), html, StringComparison.Ordinal);
        Assert.Contains("Unregister", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Register under a gateway/DCU", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Meter_page_does_not_name_a_gateway_out_of_reach_but_can_unregister()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel, tree.South);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel, tree.North);
        await RegisterAsync(meter, gateway);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, RbacScenario.Update);

        string html = await GetDeviceAsync(meter, caller);

        Assert.Contains("This meter is under a gateway/DCU that cannot be seen from here.", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"/dm/devices/{gateway}", html, StringComparison.Ordinal);
        Assert.DoesNotContain(catalog.IdText("gateway"), html, StringComparison.Ordinal);
        Assert.Contains("Unregister", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Meters_panel_is_absent_on_a_meter()
    {
        Catalog catalog = await CatalogAsync();
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);

        string html = await GetDeviceAsync(meter);

        Assert.DoesNotContain(MetersPanel, html, StringComparison.Ordinal);
        Assert.Contains(GatewayPanel, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Register_dialog_shows_the_warning_and_only_free_meters()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid other = await DeviceAsync(catalog, "other", catalog.GatewayModel);
        Guid free = await DeviceAsync(catalog, "free", catalog.MeterModel);
        Guid taken = await DeviceAsync(catalog, "taken", catalog.MeterModel);
        await RegisterAsync(taken, other);

        await RunRegisterDialogAsync(gateway, async (dialog, reference, html) =>
        {
            await dialog.SearchAsync(catalog.Marker);
            Assert.Equal([free], dialog.Candidates.Select(item => item.Id));

            Assert.Contains(RegisterWarning, html(), StringComparison.Ordinal);

            dialog.Toggle(Assert.Single(dialog.Candidates));
            await dialog.RegisterAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        Assert.Equal(gateway, (await LoadAsync(free)).Value.GatewayId);
    }

    [Fact]
    public async Task Register_dialog_on_a_meter_offers_the_gateways()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid other = await DeviceAsync(catalog, "other", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);

        await RunRegisterDialogAsync(meter, async (dialog, reference, html) =>
        {
            await dialog.SearchAsync(catalog.Marker);
            Assert.Equal([gateway, other], dialog.Candidates.Select(item => item.Id));
            Assert.Contains(RegisterWarning, html(), StringComparison.Ordinal);

            // One gateway only: the second pick replaces the first.
            dialog.PickGateway(other);
            dialog.PickGateway(gateway);
            await dialog.RegisterAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        Assert.Equal(gateway, (await LoadAsync(meter)).Value.GatewayId);
    }

    [Fact]
    public async Task One_refusal_does_not_stop_the_other_meters()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid other = await DeviceAsync(catalog, "other", catalog.GatewayModel);
        Guid first = await DeviceAsync(catalog, "a-first", catalog.MeterModel);
        Guid second = await DeviceAsync(catalog, "b-second", catalog.MeterModel);
        Guid third = await DeviceAsync(catalog, "c-third", catalog.MeterModel);

        await RunRegisterDialogAsync(gateway, async (dialog, reference, _) =>
        {
            await dialog.SearchAsync(catalog.Marker);
            Assert.Equal([first, second, third], dialog.Candidates.Select(item => item.Id));

            foreach (GetDeviceListItem meter in dialog.Candidates)
            {
                dialog.Toggle(meter);
            }

            // Someone registers the first meter elsewhere while the dialog is open.
            await RegisterAsync(first, other);
            await dialog.RegisterAsync();

            RegisterMetersDialog.Refusal refusal = Assert.Single(dialog.Refusals);
            Assert.Equal(catalog.IdText("a-first"), refusal.DeviceId);
            Assert.Equal($"This meter is already registered under {catalog.IdText("other")}. Unregister it first.", refusal.Reason);
            Assert.False(reference.Result.IsCompleted, "a refusal keeps the dialog open");
            Assert.Empty(dialog.Candidates);
        });

        Assert.Equal(other, (await LoadAsync(first)).Value.GatewayId);
        Assert.Equal(gateway, (await LoadAsync(second)).Value.GatewayId);
        Assert.Equal(gateway, (await LoadAsync(third)).Value.GatewayId);
    }

    [Fact]
    public async Task Unregister_dialog_shows_the_warning()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        await RegisterAsync(meter, gateway);
        Versioned<DeviceQueryResponse> loaded = await LoadAsync(meter);

        await RunUnregisterDialogAsync(loaded, async (dialog, reference, html) =>
        {
            Assert.Contains(UnregisterWarning, html(), StringComparison.Ordinal);
            Assert.Equal(gateway, (await LoadAsync(meter)).Value.GatewayId);

            await dialog.ConfirmAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        Assert.Null((await LoadAsync(meter)).Value.GatewayId);
    }

    [Fact]
    public async Task Unregister_of_a_meter_that_moved_to_another_gateway_changes_nothing()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid other = await DeviceAsync(catalog, "other", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        await RegisterAsync(meter, gateway);
        Versioned<DeviceQueryResponse> loaded = await LoadAsync(meter);

        // Someone moves the meter after the panel read it.
        await SendAsync(new UnregisterDeviceFromGatewayCommand(new DeviceIntenralId(meter)), loaded.Version);
        await RegisterAsync(meter, other);

        await RunUnregisterDialogAsync(loaded, async (dialog, reference, _) =>
        {
            await dialog.ConfirmAsync();

            Assert.True((await reference.Result)!.Canceled);
        });

        Assert.Equal(other, (await LoadAsync(meter)).Value.GatewayId);
    }

    // MudBlazor's own handlers of the Escape key and of a click outside the dialog.
    [Theory]
    [InlineData("HandleEscapeAsync")]
    [InlineData("HandleBackgroundClickAsync")]
    public async Task Dismissal_during_a_send_does_not_close_the_register_dialog(string dismissal)
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid other = await DeviceAsync(catalog, "other", catalog.GatewayModel);
        Guid first = await DeviceAsync(catalog, "a-first", catalog.MeterModel);
        Guid second = await DeviceAsync(catalog, "b-second", catalog.MeterModel);
        DeviceQueryResponse loaded = (await LoadAsync(gateway)).Value;

        await RunCircuitAsync(async circuit =>
        {
            Task shown = circuit.Dialogs.ShowRegisterMetersAsync(circuit.Localizer, loaded);
            var dialog = (RegisterMetersDialog)circuit.Opened!.Dialog!;
            await PickAllAsync(dialog, catalog);
            await RegisterAsync(first, other);

            circuit.Dispatcher.HoldNextCommand();
            Task sending = dialog.RegisterAsync();
            await circuit.Dispatcher.Held;
            await DismissAsync(dialog, dismissal);

            Assert.False(circuit.Opened.Result.IsCompleted, "the dialog stays open while it sends");

            circuit.Dispatcher.Release();
            await sending;

            Assert.False(circuit.Opened.Result.IsCompleted, "a refusal keeps the dialog open");
            Assert.Equal(catalog.IdText("a-first"), Assert.Single(dialog.Refusals).DeviceId);

            // Nothing is being sent any more, so the dialog can be dismissed again.
            await DismissAsync(dialog, dismissal);
            await shown.WaitAsync(TimeSpan.FromSeconds(30));
        });

        Assert.Equal(gateway, (await LoadAsync(second)).Value.GatewayId);
    }

    [Fact]
    public async Task Refusals_are_notified_when_a_navigation_closed_the_dialog()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid other = await DeviceAsync(catalog, "other", catalog.GatewayModel);
        Guid first = await DeviceAsync(catalog, "a-first", catalog.MeterModel);
        Guid second = await DeviceAsync(catalog, "b-second", catalog.MeterModel);
        DeviceQueryResponse loaded = (await LoadAsync(gateway)).Value;

        await RunCircuitAsync(async circuit =>
        {
            Task shown = circuit.Dialogs.ShowRegisterMetersAsync(circuit.Localizer, loaded);
            var dialog = (RegisterMetersDialog)circuit.Opened!.Dialog!;
            await PickAllAsync(dialog, catalog);
            await RegisterAsync(first, other);

            circuit.Dispatcher.HoldNextCommand();
            Task sending = dialog.RegisterAsync();
            await circuit.Dispatcher.Held;
            circuit.Navigate("http://localhost/dm/manufacturers");
            await shown.WaitAsync(TimeSpan.FromSeconds(30));

            circuit.Dispatcher.Release();
            await sending;

            Assert.Contains(
                $"{catalog.IdText("a-first")} was not registered: This meter is already registered under {catalog.IdText("other")}. "
                + "Unregister it first.",
                circuit.Notifications);
        });

        Assert.Equal(gateway, (await LoadAsync(second)).Value.GatewayId);
    }

    // The commands have all ended, and the dialog reads its list again to show what was refused.
    [Fact]
    public async Task Refusals_are_notified_when_a_navigation_closed_the_dialog_while_its_list_was_read()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid other = await DeviceAsync(catalog, "other", catalog.GatewayModel);
        Guid first = await DeviceAsync(catalog, "a-first", catalog.MeterModel);
        DeviceQueryResponse loaded = (await LoadAsync(gateway)).Value;

        await RunCircuitAsync(async circuit =>
        {
            Task shown = circuit.Dialogs.ShowRegisterMetersAsync(circuit.Localizer, loaded);
            var dialog = (RegisterMetersDialog)circuit.Opened!.Dialog!;
            await PickAllAsync(dialog, catalog);
            await RegisterAsync(first, other);

            circuit.Dispatcher.HoldNextList();
            Task sending = dialog.RegisterAsync();
            await circuit.Dispatcher.Held;
            circuit.Navigate("http://localhost/dm/manufacturers");
            await shown.WaitAsync(TimeSpan.FromSeconds(30));

            circuit.Dispatcher.Release();
            await sending;

            Assert.Contains(
                circuit.Notifications,
                message => message?.StartsWith($"{catalog.IdText("a-first")} was not registered:", StringComparison.Ordinal) == true);
        });
    }

    [Theory]
    [InlineData("HandleEscapeAsync")]
    [InlineData("HandleBackgroundClickAsync")]
    public async Task Dismissal_during_a_send_does_not_close_the_unregister_dialog(string dismissal)
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        await RegisterAsync(meter, gateway);
        Versioned<DeviceQueryResponse> loaded = await LoadAsync(meter);

        await RunCircuitAsync(async circuit =>
        {
            Task shown = circuit.Dialogs.ShowUnregisterMeterAsync(circuit.Localizer, meter, loaded.Value.DeviceId, loaded.Version);
            var dialog = (UnregisterMeterDialog)circuit.Opened!.Dialog!;

            circuit.Dispatcher.HoldNextCommand();
            Task sending = dialog.ConfirmAsync();
            await circuit.Dispatcher.Held;
            await DismissAsync(dialog, dismissal);

            Assert.False(circuit.Opened.Result.IsCompleted, "the dialog stays open while it sends");

            circuit.Dispatcher.Release();
            await sending;
            await shown.WaitAsync(TimeSpan.FromSeconds(30));

            Assert.False((await circuit.Opened.Result)!.Canceled);
        });
    }

    [Fact]
    public async Task Second_press_after_a_refusal_does_not_resend_the_registered_meters()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid other = await DeviceAsync(catalog, "other", catalog.GatewayModel);
        Guid first = await DeviceAsync(catalog, "a-first", catalog.MeterModel);
        Guid second = await DeviceAsync(catalog, "b-second", catalog.MeterModel);
        DeviceQueryResponse loaded = (await LoadAsync(gateway)).Value;

        await RunCircuitAsync(async circuit =>
        {
            Task shown = circuit.Dialogs.ShowRegisterMetersAsync(circuit.Localizer, loaded);
            var dialog = (RegisterMetersDialog)circuit.Opened!.Dialog!;
            await PickAllAsync(dialog, catalog);
            await RegisterAsync(first, other);

            await dialog.RegisterAsync();
            await dialog.RegisterAsync();

            Assert.Equal([first, second], circuit.Dispatcher.Registered);

            // The refused meter is freed, picked again and sent alone.
            await SendAsync(new UnregisterDeviceFromGatewayCommand(new DeviceIntenralId(first)), (await LoadAsync(first)).Version);
            await PickAllAsync(dialog, catalog);
            await dialog.RegisterAsync();
            await shown.WaitAsync(TimeSpan.FromSeconds(30));

            Assert.Equal([first, second, first], circuit.Dispatcher.Registered);
        });
    }

    [Fact]
    public async Task Meters_panel_reloads_after_its_dialog_closes()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);

        await RunCircuitAsync(async circuit =>
        {
            Assert.Contains("Meters (0)", circuit.Html(), StringComparison.Ordinal);

            Task pressed = circuit.PressAsync("RegisterAsync");
            var dialog = (RegisterMetersDialog)circuit.Opened!.Dialog!;
            await PickAllAsync(dialog, catalog);
            await dialog.RegisterAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));

            Assert.Contains("Meters (1)", circuit.Html(), StringComparison.Ordinal);
            Assert.Contains($"href=\"/dm/devices/{meter}\"", circuit.Html(), StringComparison.Ordinal);
        }, typeof(GatewayMetersPanel), gateway);
    }

    [Fact]
    public async Task Gateway_panel_reloads_after_its_dialog_closes()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        await RegisterAsync(meter, gateway);

        await RunCircuitAsync(async circuit =>
        {
            Assert.Contains(catalog.IdText("gateway"), circuit.Html(), StringComparison.Ordinal);

            Task pressed = circuit.PressAsync("UnregisterAsync");
            await ((UnregisterMeterDialog)circuit.Opened!.Dialog!).ConfirmAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));

            Assert.Contains("This meter connects directly.", circuit.Html(), StringComparison.Ordinal);
        }, typeof(DeviceGatewayPanel), meter);
    }

    [Fact]
    public async Task Reader_without_update_sees_no_buttons()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel, tree.North);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel, tree.North);
        Guid free = await DeviceAsync(catalog, "free", catalog.MeterModel, tree.North);
        await RegisterAsync(meter, gateway);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        string gatewayPage = await GetDeviceAsync(gateway, reader);
        string meterPage = await GetDeviceAsync(meter, reader);
        string freePage = await GetDeviceAsync(free, reader);

        Assert.Contains(catalog.IdText("meter"), gatewayPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Register meters", gatewayPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Unregister", gatewayPage, StringComparison.Ordinal);
        Assert.Contains(catalog.IdText("gateway"), meterPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Unregister", meterPage, StringComparison.Ordinal);
        Assert.Contains("This meter connects directly.", freePage, StringComparison.Ordinal);
        Assert.DoesNotContain("Register under a gateway/DCU", freePage, StringComparison.Ordinal);
    }

    private async Task RunRegisterDialogAsync(Guid device, Func<RegisterMetersDialog, IDialogReference, Func<string>, Task> act)
    {
        DeviceQueryResponse loaded = (await LoadAsync(device)).Value;

        await RunDialogAsync(new DialogParameters<RegisterMetersDialog> { { dialog => dialog.Device, loaded } }, act);
    }

    private Task RunUnregisterDialogAsync(
        Versioned<DeviceQueryResponse> meter, Func<UnregisterMeterDialog, IDialogReference, Func<string>, Task> act) =>
        RunDialogAsync(
            new DialogParameters<UnregisterMeterDialog>
            {
                { dialog => dialog.MeterId, meter.Value.Id },
                { dialog => dialog.MeterVersion, meter.Version },
            },
            act);

    // The last argument of act reads the page as it is rendered at that moment, the open dialog included.
    private async Task RunDialogAsync<TDialog>(
        DialogParameters<TDialog> parameters, Func<TDialog, IDialogReference, Func<string>, Task> act)
        where TDialog : ComponentBase
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", "http://localhost/dm/devices");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent page = await renderer.RenderComponentAsync<ProviderHost>(ParameterView.Empty);
            IDialogReference reference = await scope.ServiceProvider.GetRequiredService<IDialogService>()
                .ShowAsync<TDialog>("Dialog", parameters);

            await act((TDialog)reference.Dialog!, reference, () => WebUtility.HtmlDecode(page.ToHtmlString()));
        });
    }

    private static async Task PickAllAsync(RegisterMetersDialog dialog, Catalog catalog)
    {
        await dialog.SearchAsync(catalog.Marker);

        foreach (GetDeviceListItem device in dialog.Candidates)
        {
            dialog.Toggle(device);
        }
    }

    // There is no browser to press Escape or click in, so MudBlazor's handler of the dialog's container is called.
    private static Task DismissAsync(ComponentBase dialog, string handler)
    {
        object container = dialog.GetType().GetProperty("MudDialog", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(dialog)!;
        MethodInfo method = typeof(MudDialogContainer).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!;

        return (Task)method.Invoke(container, method.GetParameters().Length == 0 ? [] : [new MouseEventArgs()])!;
    }

    // Runs act as a circuit would: dialogs open with their real options, and the page may hold one of the panels.
    private async Task RunCircuitAsync(Func<Circuit, Task> act, Type? panel = null, Guid device = default)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", "http://localhost/dm/devices");
        HoldingDispatcher dispatcher = new(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
        await using var renderer = new HtmlRenderer(
            new CircuitServices(scope.ServiceProvider, dispatcher), scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            ComponentBase? shown = null;
            HtmlRootComponent page = await renderer.RenderComponentAsync<ProviderHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>
                {
                    [nameof(ProviderHost.Panel)] = panel,
                    [nameof(ProviderHost.Device)] = device,
                    [nameof(ProviderHost.OnPanel)] = (Action<ComponentBase>)(component => shown = component),
                }));

            await act(new Circuit(scope.ServiceProvider, dispatcher, page, shown));
        });
    }

    private async Task<Catalog> CatalogAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");
        DeviceModelInternalId meterModel = await CatalogSeed.ModelAsync(dispatcher, manufacturer, $"meter-{marker}");
        ErrorOr<AddDeviceModelCommandResponse> gatewayModel = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new AddDeviceModelCommand(manufacturer, new DeviceModelName($"gateway-{marker}"), DeviceKind.Gateway));
        Assert.False(gatewayModel.IsError);

        return new Catalog(marker, meterModel, new DeviceModelInternalId(gatewayModel.Value.Id));
    }

    // A device in the given scope (the root when none).
    private async Task<Guid> DeviceAsync(Catalog catalog, string name, DeviceModelInternalId model, Guid? scopeId = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        if (scopeId is { } id)
        {
            scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(id);
        }

        return await CatalogSeed.DeviceAsync(
            scope.ServiceProvider.GetRequiredService<ISerginDispatcher>(), catalog.IdText(name), model);
    }

    private async Task RegisterAsync(Guid meter, Guid gateway) =>
        await SendAsync(
            new RegisterDeviceUnderGatewayCommand(new DeviceIntenralId(meter), new DeviceIntenralId(gateway)),
            (await LoadAsync(meter)).Version);

    private async Task SendAsync<TResponse>(IRequest<ErrorOr<TResponse>> command, RowVersion version)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<Versioned<TResponse>> sent =
            await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendVersionedAsync(command, version);
        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
    }

    private async Task<Versioned<DeviceQueryResponse>> LoadAsync(Guid device)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<Versioned<DeviceQueryResponse>> loaded = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(device)));
        Assert.False(loaded.IsError);

        return loaded.Value;
    }

    private async Task<string> GetDeviceAsync(Guid device, IUserContext? caller = null)
    {
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder =>
        {
            if (caller is not null)
            {
                builder.ConfigureTestServices(services => services.AddSingleton<IUserContextFactory>(new FixedUserContextFactory(caller)));
            }
        });

        using HttpClient client = host.CreateClient();
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/dm/devices/{device}", UriKind.Relative));
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"The device page answered {response.StatusCode}.");

        return html;
    }

    private sealed record Catalog(string Marker, DeviceModelInternalId MeterModel, DeviceModelInternalId GatewayModel)
    {
        public string IdText(string name) => $"{Marker}-{name}";
    }

    private sealed class FixedUserContextFactory(IUserContext caller) : IUserContextFactory
    {
        public IUserContext CreateUserContext() => caller;
    }

    private sealed class Circuit
    {
        private readonly IServiceProvider services;
        private readonly HtmlRootComponent page;
        private readonly ComponentBase? panel;

        public Circuit(IServiceProvider services, HoldingDispatcher dispatcher, HtmlRootComponent page, ComponentBase? panel)
        {
            this.panel = panel;
            this.services = services;
            this.page = page;
            Dispatcher = dispatcher;
            Dialogs.DialogInstanceAddedAsync += reference =>
            {
                Opened = reference;
                return Task.CompletedTask;
            };
        }

        public HoldingDispatcher Dispatcher { get; }

        public IDialogService Dialogs => services.GetRequiredService<IDialogService>();

        public IStringLocalizer Localizer => services.GetRequiredService<IStringLocalizer>();

        /// <summary>The dialog opened last.</summary>
        public IDialogReference? Opened { get; private set; }

        public IEnumerable<string?> Notifications =>
            services.GetRequiredService<ISnackbar>().ShownSnackbars.Select(snackbar => snackbar.Message);

        public string Html() => WebUtility.HtmlDecode(page.ToHtmlString());

        /// <summary>Runs a button's handler of the page's panel as an event does, so the panel renders again after it.</summary>
        public Task PressAsync(string handler)
        {
            MethodInfo method = panel!.GetType().GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!;

            return EventCallback.Factory.Create(panel, method.CreateDelegate<Func<Task>>(panel)).InvokeAsync();
        }

        public void Navigate(string uri)
        {
            NavigationManager navigation = services.GetRequiredService<NavigationManager>();
            typeof(NavigationManager).GetProperty(nameof(NavigationManager.Uri))!.SetValue(navigation, uri);
            typeof(NavigationManager).GetMethod("NotifyLocationChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(navigation, [false]);
        }
    }

    private sealed class CircuitServices(IServiceProvider inner, ISerginDispatcher dispatcher) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(ISerginDispatcher) ? dispatcher : inner.GetService(serviceType);
    }

    /// <summary>Remembers the meters it was told to register, and can hold one command or one device list until it is released.</summary>
    private sealed class HoldingDispatcher(ISerginDispatcher inner) : ISerginDispatcher
    {
        private readonly TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool armed;
        private bool listArmed;

        public List<Guid> Registered { get; } = [];

        public Task Held => held.Task.WaitAsync(TimeSpan.FromSeconds(30));

        public void HoldNextCommand() => armed = true;

        public void HoldNextList() => listArmed = true;

        public void Release() => released.TrySetResult();

        public async Task<ErrorOr<TResponse>> SendAsync<TResponse>(
            IRequest<ErrorOr<TResponse>> request, CancellationToken cancellationToken = default)
        {
            if (listArmed && request is GetDeviceListQueryCommand)
            {
                listArmed = false;
                held.TrySetResult();
                await released.Task;
            }

            return await inner.SendAsync(request, cancellationToken);
        }

        public async Task<ErrorOr<Versioned<TResponse>>> SendVersionedAsync<TResponse>(
            IRequest<ErrorOr<TResponse>> request, RowVersion? expected = null, CancellationToken cancellationToken = default)
        {
            if (request is RegisterDeviceUnderGatewayCommand register)
            {
                Registered.Add(register.Id.Value);
            }

            if (armed && request is RegisterDeviceUnderGatewayCommand or UnregisterDeviceFromGatewayCommand)
            {
                armed = false;
                held.TrySetResult();
                await released.Task;
            }

            return await inner.SendVersionedAsync(request, expected, cancellationToken);
        }
    }

    private sealed class ProviderHost : ComponentBase
    {
        [Parameter]
        public Type? Panel { get; set; }

        [Parameter]
        public Guid Device { get; set; }

        [Parameter]
        public Action<ComponentBase>? OnPanel { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<MudDialogProvider>(1);
            builder.CloseComponent();

            if (Panel is not null)
            {
                builder.OpenComponent(2, Panel);
                builder.AddAttribute(3, "Context", new SerginDetailPanelContext(Device, ParentId: null, Generation: 0));
                builder.AddComponentReferenceCapture(4, panel => OnPanel?.Invoke((ComponentBase)panel));
                builder.CloseComponent();
            }
        }
    }
}
