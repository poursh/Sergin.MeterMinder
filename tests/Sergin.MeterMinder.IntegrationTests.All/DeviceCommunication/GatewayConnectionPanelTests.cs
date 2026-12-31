using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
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
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetByDevice;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetGatewayAddresses;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetGatewayAddress;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.RegisterUnderGateway;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.MeterMinder.IntegrationTests.All.Lists;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// What the Connection panel shows of a gateway: on the gateway, how many meters it serves at once and its meters' addresses;
/// on a meter, the gateway and the meter's address there; and the dialog both set an address with.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed partial class GatewayConnectionPanelTests(SerginWebApiFactory<Program> factory)
{
    private const string AddressA = "0A0B0C01";
    private const string AddressB = "0A0B0C02";

    private static readonly string[] refusedNetworks = ["256", "-1", "x", " "];

    private readonly DeviceProfileCommandTests commands = new(factory);

    [Fact]
    public async Task Gateway_panel_shows_effective_limit_and_source()
    {
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel);
        await WaitForModelProfileAsync(world.GatewayModel);
        await commands.ExecuteAsync(
            "UPDATE dc.device_model_profile SET connection_profile_id = @connection WHERE device_model_id = @model;",
            ("connection", await ConnectionProfileAsync(limit: 1)),
            ("model", world.GatewayModel.Value));

        Assert.Equal(["Meters served at once", "1 (one after another)", "From model"], RowOf(await GetDeviceAsync(gateway.Id), "Meters served at once"));

        await commands.ExecuteAsync(
            "UPDATE dc.device_profile SET connection_profile_id = @connection WHERE id = @profile;",
            ("connection", await ConnectionProfileAsync(limit: 4)),
            ("profile", gateway.Profile));

        string html = await GetDeviceAsync(gateway.Id);
        Assert.Equal(["Meters served at once", "4 (interleaved)", "Own"], RowOf(html, "Meters served at once"));
        Assert.DoesNotContain("Meter addresses", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Gateway_panel_lists_meter_addresses_and_status()
    {
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel);
        Device ready = await MeterAsync(world, "a-ready", gateway);
        Device pending = await MeterAsync(world, "b-pending", gateway);
        await DeviceAsync(world, "c-direct", world.MeterModel);
        await SetAddressAsync(ready, 7, AddressA);
        await commands.ExecuteAsync(
            "UPDATE dc.device_profile SET status = 'Ready', pending_reason = NULL WHERE id = @profile;", ("profile", ready.Profile));

        string html = AddressListOf(await GetDeviceAsync(gateway.Id));

        Assert.Equal([ready.IdText, "7", AddressA, "Ready", "Change address"], RowOf(html, ready.IdText));
        Assert.Equal([pending.IdText, "Not set", "Not set", "Pending", "Set address"], RowOf(html, pending.IdText));
        Assert.Contains($"href=\"/dm/devices/{ready.Id}\"", html, StringComparison.Ordinal);
        Assert.Contains($"aria-label=\"Set address of {pending.IdText}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(world.IdText("c-direct"), html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Address_list_hides_meters_out_of_reach()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel, tree.North);
        Device near = await MeterAsync(world, "near", gateway, tree.Feeder1);
        Device far = await MeterAsync(world, "far", gateway, tree.South);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);

        string html = await GetDeviceAsync(gateway.Id, caller);
        ErrorOr<IReadOnlyList<GatewayAddressItem>> listed = await AddressesAsync(gateway.Id, caller, tree.North);

        Assert.Contains(near.IdText, AddressListOf(html), StringComparison.Ordinal);
        Assert.DoesNotContain(far.IdText, html, StringComparison.Ordinal);
        Assert.DoesNotContain("Set address", html, StringComparison.Ordinal);
        Assert.False(listed.IsError);
        Assert.Equal(near.Profile, Assert.Single(listed.Value).ProfileId);
    }

    [Fact]
    public async Task Address_list_needs_the_gateway_in_reach_and_the_read_right_on_its_scope()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel, tree.North);
        await MeterAsync(world, "near", gateway, tree.Feeder1);
        TestCaller elsewhere = await tree.CreateGrantedCallerAsync(
            tree.South, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);
        TestCaller without = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid role = await tree.CreateRoleAsync(
            tree.South, $"list-{Guid.CreateVersion7():N}"[..20], inheritable: true, DeviceProfilePermissions.Read.Permission);
        Assert.False((await tree.AssignAsync(without.Id.Value, role, tree.South, includeSubtree: true)).IsError);

        Assert.Equal(ErrorType.NotFound, (await AddressesAsync(gateway.Id, elsewhere, tree.South)).FirstError.Type);
        Assert.Equal(DeviceProfileErrorCodes.NotPermittedOnScope, (await AddressesAsync(gateway.Id, without, tree.North)).FirstError.Code);
    }

    [Fact]
    public async Task Meter_panel_shows_gateway_and_address()
    {
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await MeterAsync(world, "meter", gateway);

        string before = PanelOf(await GetDeviceAsync(meter.Id));

        Assert.Equal(["Gateway/DCU", gateway.IdText, string.Empty], RowOf(before, "Gateway/DCU"));
        Assert.Contains($"href=\"/dm/devices/{gateway.Id}\"", before, StringComparison.Ordinal);
        Assert.Equal(["Gateway network id", "Not set", string.Empty], RowOf(before, "Gateway network id"));
        Assert.Equal(["Physical address", "Not set", string.Empty], RowOf(before, "Physical address"));
        Assert.Contains("Set address", before, StringComparison.Ordinal);
        Assert.DoesNotContain("Meters served at once", before, StringComparison.Ordinal);

        await SetAddressAsync(meter, 0, AddressA);
        string after = PanelOf(await GetDeviceAsync(meter.Id));

        Assert.Equal(["Gateway network id", "0", "Own"], RowOf(after, "Gateway network id"));
        Assert.Equal(["Physical address", AddressA, "Own"], RowOf(after, "Physical address"));
        Assert.Contains("Change address", after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Meter_panel_does_not_name_a_gateway_out_of_reach_but_can_set_the_address()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel, tree.South);
        Device meter = await MeterAsync(world, "meter", gateway, tree.North);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission, DeviceProfilePermissions.Update.Permission);

        string html = await GetDeviceAsync(meter.Id, caller);

        Assert.Equal("Cannot be seen from here", RowOf(PanelOf(html), "Gateway/DCU")[1]);
        Assert.DoesNotContain(gateway.IdText, html, StringComparison.Ordinal);
        Assert.DoesNotContain($"/dm/devices/{gateway.Id}", html, StringComparison.Ordinal);
        Assert.Contains("Set address", PanelOf(html), StringComparison.Ordinal);

        await SetAddressAsync(meter, 2, AddressA, caller, tree.North);

        Assert.Equal(["Physical address", AddressA, "Own"], RowOf(PanelOf(await GetDeviceAsync(meter.Id, caller)), "Physical address"));
    }

    // DeviceManagement refuses to delete a gateway that has meters, so the row is marked as another writer would leave it.
    [Fact]
    public async Task Meter_panel_does_not_name_a_deleted_gateway_but_can_set_the_address()
    {
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await MeterAsync(world, "meter", gateway);
        await commands.ExecuteAsync("UPDATE dm.device SET deleted_at_utc = now(), deleted_by = created_by WHERE id = @gateway;", ("gateway", gateway.Id));

        string html = await GetDeviceAsync(meter.Id);

        Assert.Equal("Cannot be seen from here", RowOf(PanelOf(html), "Gateway/DCU")[1]);
        Assert.DoesNotContain(gateway.IdText, html, StringComparison.Ordinal);
        Assert.DoesNotContain($"/dm/devices/{gateway.Id}", html, StringComparison.Ordinal);
        Assert.Contains("Set address", PanelOf(html), StringComparison.Ordinal);

        await SetAddressAsync(meter, 2, AddressA);

        Assert.Equal(["Physical address", AddressA, "Own"], RowOf(PanelOf(await GetDeviceAsync(meter.Id)), "Physical address"));
    }

    [Fact]
    public async Task Direct_meter_panel_shows_no_gateway_rows()
    {
        World world = await WorldAsync();
        Device meter = await DeviceAsync(world, "meter", world.MeterModel);

        string html = PanelOf(await GetDeviceAsync(meter.Id));

        Assert.Contains("From Device Communication", html, StringComparison.Ordinal);

        foreach (string absent in new[] { "Gateway/DCU", "Gateway network id", "Physical address", "Set address", "Meters served at once", "Meter addresses" })
        {
            Assert.DoesNotContain(absent, html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Dialog_prefills_network_0()
    {
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await MeterAsync(world, "meter", gateway);

        await RunAsync(meter.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("SetAddressAsync");

            Assert.Equal("0", circuit.Dialog.NetworkId);
            Assert.Null(circuit.Dialog.PhysicalAddress);
            Assert.Contains($"How the gateway/DCU {gateway.IdText} finds this meter on its own network.", circuit.Html(), StringComparison.Ordinal);
            Assert.Contains("0 when the gateway/DCU has one network.", circuit.Html(), StringComparison.Ordinal);

            circuit.Dialog.PhysicalAddress = "0a 0b 0c 01";
            await circuit.SaveAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));

            // The panel read the profile again: the next dialog starts from what was saved, at the new version.
            Assert.Equal(["Physical address", AddressA, "Own"], RowOf(circuit.Html(), "Physical address"));
            pressed = circuit.PressAsync("SetAddressAsync");
            Assert.Equal(AddressA, circuit.Dialog.PhysicalAddress);
            circuit.Dialog.NetworkId = "255";
            await circuit.SaveAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));
        });

        Assert.Equal(new GatewayNetworkId(255), (await commands.LoadAsync(meter.Profile)).GatewayNetworkId);
    }

    [Fact]
    public async Task Dialog_keeps_what_was_typed_on_a_refusal()
    {
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel);
        Device first = await MeterAsync(world, "a-first", gateway);
        Device second = await MeterAsync(world, "b-second", gateway);
        await SetAddressAsync(first, 3, AddressA);

        await RunAsync(second.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("SetAddressAsync");
            SetGatewayAddressDialog dialog = circuit.Dialog;
            dialog.PhysicalAddress = AddressA;

            foreach (string network in refusedNetworks)
            {
                dialog.NetworkId = network;
                await circuit.SaveAsync();

                Assert.Contains("Enter a number from 0 to 255.", circuit.Html(), StringComparison.Ordinal);
                Assert.Equal((network, AddressA), (dialog.NetworkId, dialog.PhysicalAddress));
            }

            dialog.NetworkId = "3";
            await circuit.SaveAsync();

            Assert.Contains(
                $"Another meter of this Gateway/DCU already has the address {AddressA} on network 3.", circuit.Html(), StringComparison.Ordinal);
            Assert.DoesNotContain("Enter a number from 0 to 255.", circuit.Html(), StringComparison.Ordinal);
            Assert.Equal(("3", AddressA), (dialog.NetworkId, dialog.PhysicalAddress));

            // The profile moves on (new keys) while the dialog is open: what was typed is kept, and the second save goes through.
            await commands.SetKeysAsync(second.Profile, DeviceProfileCommandTests.KeyA, null, null);
            dialog.PhysicalAddress = AddressB;
            await circuit.SaveAsync();

            Assert.False(circuit.Opened!.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.Equal(AddressB, dialog.PhysicalAddress);

            await circuit.SaveAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));
        });

        Assert.Equal(AddressB, (await commands.LoadAsync(second.Profile)).GatewayPhysicalAddress?.ToString());
    }

    // The address was typed for the gateway the dialog named: under another one it could reach a different meter.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Dialog_does_not_save_under_another_gateway(bool toAnother)
    {
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await MeterAsync(world, "meter", gateway);

        await RunAsync(meter.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("SetAddressAsync");
            circuit.Dialog.PhysicalAddress = AddressA;
            await new DeviceManagementCopyTests(factory).DeliverAsync(
                "dm.device.gateway-set.v1",
                new DeviceGatewaySetIntegrationEvent(
                    Guid.CreateVersion7(), DateTime.UtcNow.AddMinutes(1), meter.Id, toAnother ? Guid.CreateVersion7() : null));

            await circuit.SaveAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));

            Assert.Contains("The meter's gateway/DCU changed meanwhile, so the address was not saved.", circuit.Notifications);
        });

        Assert.Null((await commands.LoadAsync(meter.Profile)).GatewayPhysicalAddress);
    }

    // MudBlazor's own handlers of the Escape key and of a click outside the dialog.
    [Theory]
    [InlineData("HandleEscapeAsync")]
    [InlineData("HandleBackgroundClickAsync")]
    public async Task Dismissal_during_a_send_does_not_close_the_dialog(string dismissal)
    {
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await MeterAsync(world, "meter", gateway);

        await RunAsync(meter.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("SetAddressAsync");
            SetGatewayAddressDialog dialog = circuit.Dialog;
            dialog.PhysicalAddress = "not hex";
            circuit.Dispatcher.HoldNextCommand();
            Task sending = circuit.SaveAsync();
            await circuit.Dispatcher.Held;
            await DismissAsync(dialog, dismissal);

            Assert.False(circuit.Opened!.Result.IsCompleted, "the dialog stays open while it sends");
            Assert.True(CancelIsDisabled(circuit.Html()), "Cancel is disabled while the dialog sends");

            circuit.Dispatcher.Release();
            await sending;

            Assert.Contains("A physical address is 1 to 32 bytes", circuit.Html(), StringComparison.Ordinal);
            Assert.False(CancelIsDisabled(circuit.Html()), "Cancel is enabled again after the refusal");

            // Nothing is being sent any more, so the dialog can be dismissed again.
            await DismissAsync(dialog, dismissal);
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));
        });
    }

    [Fact]
    public async Task Address_list_reads_again_after_its_dialog_saves()
    {
        World world = await WorldAsync();
        Device gateway = await DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await MeterAsync(world, "meter", gateway);

        await RunAsync(
            gateway.Id,
            async circuit =>
            {
                Task pressed = circuit.PressAsync("SetFirstAddressAsync");
                Assert.Equal("0", circuit.Dialog.NetworkId);
                circuit.Dialog.PhysicalAddress = AddressA;
                await circuit.SaveAsync();
                await pressed.WaitAsync(TimeSpan.FromSeconds(30));

                Assert.Equal([meter.IdText, "0", AddressA, "Pending", "Change address"], RowOf(circuit.Html(), meter.IdText));
            },
            typeof(AddressListHost));
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag { get; }

    /// <summary>The texts of the cells of the table row whose first cell reads <paramref name="first"/>.</summary>
    internal static string[] RowOf(string html, string first)
    {
        string[][] rows =
        [
            .. html.Split("<tr").Skip(1)
                .Select(row => row[(row.IndexOf('>', StringComparison.Ordinal) + 1)..].Split("</tr>")[0])
                .Select(row => row.Split("</td>")[..^1].Select(cell => Tag.Replace(cell, string.Empty).Trim()).ToArray()),
        ];

        return Assert.Single(rows, row => row.Length > 0 && row[0] == first);
    }

    internal static string PanelOf(string html) => From(html, "dc-connection-panel");

    internal static string AddressListOf(string html) => From(html, "dc-gateway-addresses");

    private static string From(string html, string marker)
    {
        int at = html.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(at >= 0, $"The page shows no {marker}.");

        return html[at..];
    }

    internal static bool CancelIsDisabled(string html)
    {
        int at = html.LastIndexOf(">Cancel<", StringComparison.Ordinal);
        string button = html[html.LastIndexOf("<button", at, StringComparison.Ordinal)..at];

        return button[..button.IndexOf('>', StringComparison.Ordinal)].Contains(" disabled", StringComparison.Ordinal);
    }

    // There is no browser to press Escape or click in, so MudBlazor's handler of the dialog's container is called.
    internal static Task DismissAsync(ComponentBase dialog, string handler)
    {
        object container = dialog.GetType().GetProperty("MudDialog", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(dialog)!;
        MethodInfo method = typeof(MudDialogContainer).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!;

        return (Task)method.Invoke(container, method.GetParameters().Length == 0 ? [] : [new MouseEventArgs()])!;
    }

    internal async Task<World> WorldAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");
        DeviceModelInternalId meterModel = await CatalogSeed.ModelAsync(dispatcher, manufacturer, $"meter-{marker}");
        ErrorOr<AddDeviceModelCommandResponse> gatewayModel = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new AddDeviceModelCommand(manufacturer, new DeviceModelName($"gateway-{marker}"), DeviceKind.Gateway));
        AssertSucceeded(gatewayModel);

        return new World(marker, manufacturer, meterModel, new DeviceModelInternalId(gatewayModel.Value.Id));
    }

    /// <summary>A device in the given scope (the root when none), once the Connector has opened its profile and copied its model.</summary>
    internal async Task<Device> DeviceAsync(World world, string name, DeviceModelInternalId model, Guid? scopeId = null)
    {
        Guid id;

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            if (scopeId is { } set)
            {
                scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(set);
            }

            id = await CatalogSeed.DeviceAsync(
                scope.ServiceProvider.GetRequiredService<ISerginDispatcher>(), world.IdText(name), model);
        }

        DeviceProfile profile = await commands.WaitForLiveProfileAsync(id);
        await UntilAsync(async () => await new DeviceManagementCopyTests(factory).ReadModelAsync(model.Value) is not null);

        return new Device(id, profile.Id.Value, world.IdText(name));
    }

    /// <summary>A meter registered under <paramref name="gateway"/> in DeviceManagement, once the Connector's profile of it says so.</summary>
    internal async Task<Device> MeterAsync(World world, string name, Device gateway, Guid? scopeId = null)
    {
        Device meter = await DeviceAsync(world, name, world.MeterModel, scopeId);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
            ErrorOr<Versioned<DeviceQueryResponse>> loaded =
                await dispatcher.SendVersionedAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(meter.Id)));
            AssertSucceeded(loaded);
            AssertSucceeded(await dispatcher.SendVersionedAsync(
                new RegisterDeviceUnderGatewayCommand(new DeviceIntenralId(meter.Id), new DeviceIntenralId(gateway.Id)), loaded.Value.Version));
        }

        await UntilAsync(async () => (await commands.LoadAsync(meter.Profile)).GatewayDeviceId?.Value == gateway.Id);

        return meter;
    }

    private Task WaitForModelProfileAsync(DeviceModelInternalId model) => UntilAsync(async () =>
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
            .GetByModelAsync(new DeviceModelReference(model.Value)) is not null;
    });

    // Delivers DeviceManagement's events until the Connector shows what a test waits for.
    private async Task UntilAsync(Func<Task<bool>> reached)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        IOutboxRelaySource dm = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "dm");

        while (!await reached())
        {
            Assert.True(DateTime.UtcNow < deadline, "DeviceManagement's change did not reach the Connector in time.");
            await dm.RelayOnceAsync(CancellationToken.None);
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    internal async Task<Guid> ConnectionProfileAsync(int limit)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<CreateConnectionProfileCommandResponse> created = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAsync(new CreateConnectionProfileCommand(
                new ConnectionProfileName($"limit-{Guid.CreateVersion7()}"), new ClientSap(1), new ClientSystemTitle("SRG00001"),
                new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), IsDefault: false, limit));
        AssertSucceeded(created);

        return created.Value.Id;
    }

    internal async Task SetAddressAsync(Device meter, byte networkId, string hex, IUserContext? caller = null, Guid? scopeId = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        if (caller is not null)
        {
            scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        }

        if (scopeId is { } set)
        {
            scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(set);
        }

        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<DeviceProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceProfileByDeviceIdQueryCommand(meter.Id));
        AssertSucceeded(loaded);
        AssertSucceeded(await dispatcher.SendVersionedAsync(
            new SetGatewayAddressCommand(new DeviceProfileId(meter.Profile), networkId, hex), loaded.Value.Version));
    }

    private async Task<ErrorOr<IReadOnlyList<GatewayAddressItem>>> AddressesAsync(Guid gateway, IUserContext caller, Guid scopeId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scopeId);

        return await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(new GetGatewayAddressesQueryCommand(gateway));
    }

    private static void AssertSucceeded<T>(ErrorOr<T> result) =>
        Assert.False(result.IsError, result.IsError ? $"{result.FirstError.Code}: {result.FirstError.Description}" : string.Empty);

    /// <summary>DeviceManagement's device page, rendered for <paramref name="caller"/> (the development user when none).</summary>
    internal Task<string> GetDeviceAsync(Guid device, IUserContext? caller = null) => GetPageAsync($"/dm/devices/{device}", caller);

    /// <summary>The page at <paramref name="path"/>, rendered for <paramref name="caller"/> (the development user when none).</summary>
    internal async Task<string> GetPageAsync(string path, IUserContext? caller = null)
    {
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder =>
        {
            if (caller is not null)
            {
                builder.ConfigureTestServices(services => services.AddSingleton<IUserContextFactory>(new FixedUserContextFactory(caller)));
            }
        });

        using HttpClient client = host.CreateClient();
        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative));
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} answered {response.StatusCode}.");

        return html;
    }

    // Runs act as a circuit would, on a page that holds the Connection panel of the device (or the given panel of the given record).
    internal async Task RunAsync(Guid device, Func<Circuit, Task> act, Type? panel = null)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/dm/devices/{device}");
        HoldingDispatcher dispatcher = new(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
        await using var renderer = new HtmlRenderer(
            new CircuitServices(scope.ServiceProvider, dispatcher), scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            ComponentBase? shown = null;
            HtmlRootComponent page = await renderer.RenderComponentAsync<ProviderHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>
                {
                    [nameof(ProviderHost.Panel)] = panel ?? typeof(DeviceConnectionPanel),
                    [nameof(ProviderHost.Device)] = device,
                    [nameof(ProviderHost.OnPanel)] = (Action<ComponentBase>)(component => shown = component),
                }));

            await act(new Circuit(scope.ServiceProvider, dispatcher, page, shown!));
        });
    }

    internal sealed record World(string Marker, ManufacturerId Manufacturer, DeviceModelInternalId MeterModel, DeviceModelInternalId GatewayModel)
    {
        public string IdText(string name) => $"{Marker}-{name}";
    }

    /// <param name="Id">DeviceManagement's internal id.</param>
    /// <param name="Profile">The Connector's profile of it.</param>
    internal sealed record Device(Guid Id, Guid Profile, string IdText);

    private sealed class FixedUserContextFactory(IUserContext caller) : IUserContextFactory
    {
        public IUserContext CreateUserContext() => caller;
    }

    internal sealed class Circuit
    {
        private readonly IServiceProvider services;
        private readonly HtmlRootComponent page;
        private readonly ComponentBase panel;

        public Circuit(IServiceProvider services, HoldingDispatcher dispatcher, HtmlRootComponent page, ComponentBase panel)
        {
            this.services = services;
            this.page = page;
            this.panel = panel;
            Dispatcher = dispatcher;
            services.GetRequiredService<IDialogService>().DialogInstanceAddedAsync += reference =>
            {
                Opened = reference;
                return Task.CompletedTask;
            };
        }

        public HoldingDispatcher Dispatcher { get; }

        /// <summary>The dialog opened last.</summary>
        public IDialogReference? Opened { get; private set; }

        public SetGatewayAddressDialog Dialog => (SetGatewayAddressDialog)Opened!.Dialog!;

        public IEnumerable<string?> Notifications =>
            services.GetRequiredService<ISnackbar>().ShownSnackbars.Select(snackbar => snackbar.Message);

        public string Html() => WebUtility.HtmlDecode(page.ToHtmlString());

        /// <summary>Presses the open dialog's Save, so the dialog renders again as it does after an event.</summary>
        public Task SaveAsync() => EventCallback.Factory.Create(Dialog, Dialog.SaveAsync).InvokeAsync();

        /// <summary>Runs a button's handler of the page's panel as an event does, so the panel renders again after it.</summary>
        public Task PressAsync(string handler)
        {
            MethodInfo method = panel.GetType().GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!;

            return EventCallback.Factory.Create(panel, method.CreateDelegate<Func<Task>>(panel)).InvokeAsync();
        }
    }

    private sealed class CircuitServices(IServiceProvider inner, ISerginDispatcher dispatcher) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(ISerginDispatcher) ? dispatcher : inner.GetService(serviceType);
    }

    /// <summary>Can hold one address or password command until it is released.</summary>
    internal sealed class HoldingDispatcher(ISerginDispatcher inner) : ISerginDispatcher
    {
        private readonly TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool armed;

        public Task Held => held.Task.WaitAsync(TimeSpan.FromSeconds(30));

        public void HoldNextCommand() => armed = true;

        public void Release() => released.TrySetResult();

        public Task<ErrorOr<TResponse>> SendAsync<TResponse>(
            IRequest<ErrorOr<TResponse>> request, CancellationToken cancellationToken = default) =>
            inner.SendAsync(request, cancellationToken);

        public async Task<ErrorOr<Versioned<TResponse>>> SendVersionedAsync<TResponse>(
            IRequest<ErrorOr<TResponse>> request, RowVersion? expected = null, CancellationToken cancellationToken = default)
        {
            if (armed && request is SetGatewayAddressCommand or SetDevicePasswordCommand)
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
        public Type Panel { get; set; } = default!;

        [Parameter]
        public Guid Device { get; set; }

        [Parameter]
        public Action<ComponentBase> OnPanel { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<MudDialogProvider>(1);
            builder.CloseComponent();
            builder.OpenComponent(2, Panel);
            builder.AddAttribute(3, "Context", new SerginDetailPanelContext(Device, ParentId: null, Generation: 0));
            builder.AddComponentReferenceCapture(4, panel => OnPanel((ComponentBase)panel));
            builder.CloseComponent();
        }
    }

    /// <summary>The address list of a gateway, and a handler that presses the button of its first row.</summary>
    private sealed class AddressListHost : ComponentBase
    {
        private GatewayAddressList? list;

        [Parameter]
        public SerginDetailPanelContext Context { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<GatewayAddressList>(0);
            builder.AddComponentParameter(1, nameof(GatewayAddressList.GatewayDeviceId), Context.RecordId);
            builder.AddComponentParameter(2, nameof(GatewayAddressList.GatewayDeviceIdText), "gateway");
            builder.AddComponentParameter(3, nameof(GatewayAddressList.CanUpdate), true);
            builder.AddComponentReferenceCapture(4, instance => list = (GatewayAddressList)instance);
            builder.CloseComponent();
        }

        // The list receives the event, as it does from its own button; the factory would pick this host, the lambda's target.
        internal Task SetFirstAddressAsync() =>
            new EventCallback(list, (Func<Task>)(() => list!.SetAddressAsync(list.Items[0]))).InvokeAsync();
    }
}
