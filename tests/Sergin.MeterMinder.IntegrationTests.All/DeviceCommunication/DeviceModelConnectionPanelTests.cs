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
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetFirmwareConnection;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetKeys;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles.Components;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Lists;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The Connection panel the Connector adds to DeviceManagement's device model page: the standard, connection profile and
/// default keys (set or not, never their bytes), the count of inheriting devices, the not-opened state, the whole panel
/// hidden without the read right, and the Edit connection dialog's stale-version behaviour.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceModelConnectionPanelTests(SerginWebApiFactory<Program> factory)
{
    private const string KeyA = "A0A1A2A3A4A5A6A7A8A9AAABACADAEAF";
    private const string KeyB = "B0B1B2B3B4B5B6B7B8B9BABBBCBDBEBF";

    [Fact]
    public async Task Model_page_shows_connection_panel()
    {
        (Guid manufacturer, Guid model) = await CatalogModelAsync();
        await OpenModelProfileAsync(model, Fid2Standard.StandardCode, KeyA, KeyB);
        await OpenDeviceProfileAsync(model, ownKeys: 0);
        await OpenDeviceProfileAsync(model, ownKeys: 1);
        await OpenDeviceProfileAsync(model, ownKeys: 3);

        string html = await GetModelAsync(manufacturer, model);

        Assert.Contains("From Device Communication", html, StringComparison.Ordinal);
        Assert.Contains("FID2", html, StringComparison.Ordinal);
        Assert.Contains("2 of 3 devices inherit these keys", html, StringComparison.Ordinal);
        Assert.Contains("Edit connection", html, StringComparison.Ordinal);
        Assert.Contains("Set default keys", html, StringComparison.Ordinal);
        Assert.Contains("History", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Panel_lists_the_models_firmware_versions_with_their_source()
    {
        (Guid manufacturer, Guid model) = await CatalogModelAsync();
        await OpenModelProfileAsync(model, DeviceStandardCode.Generic, KeyA, KeyB);
        var overridden = Guid.CreateVersion7();
        await DeliverFirmwareAsync(model, overridden, "1.2.0");
        await DeliverFirmwareAsync(model, Guid.CreateVersion7(), "2.0.0");
        await DeliverFirmwareAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), "9.9.9-other-model");
        (Guid connection, string connectionName) = await CreateConnectionProfileAsync();
        await SetFirmwareConnectionAsync(model, overridden, connection);

        string html = await GetModelAsync(manufacturer, model);

        Assert.Contains("Connection profile per firmware", html, StringComparison.Ordinal);
        Assert.Contains("1.2.0", html, StringComparison.Ordinal);
        Assert.Contains("2.0.0", html, StringComparison.Ordinal);
        Assert.DoesNotContain("9.9.9-other-model", html, StringComparison.Ordinal);
        Assert.Contains(connectionName, html, StringComparison.Ordinal);
        Assert.Contains("From model", html, StringComparison.Ordinal);
        Assert.Contains("data-firmware-action=\"change\"", html, StringComparison.Ordinal);
        Assert.Contains("data-firmware-action=\"clear\"", html, StringComparison.Ordinal);
        Assert.Contains("data-firmware-action=\"set\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(KeyA, html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(KeyB, html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Firmware_actions_are_hidden_without_the_update_right()
    {
        (Guid manufacturer, Guid model) = await CatalogModelAsync();
        await OpenModelProfileAsync(model, DeviceStandardCode.Generic, null, null);
        await DeliverFirmwareAsync(model, Guid.CreateVersion7(), "3.1.0");
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            AuthorizationScope.RootId, ManufacturerPermissions.Read.Permission, DeviceModelProfilePermissions.Read.Permission);

        string html = await GetModelAsync(manufacturer, model, caller);

        Assert.Contains("From Device Communication", html, StringComparison.Ordinal);
        Assert.Contains("3.1.0", html, StringComparison.Ordinal);
        Assert.Contains("From model", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-firmware-action", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Set_firmware_dialog_keeps_the_choice_on_a_stale_version_then_saves()
    {
        (_, Guid model) = await CatalogModelAsync();
        Guid profile = await OpenModelProfileAsync(model, DeviceStandardCode.Generic, null, null);
        var firmware = Guid.CreateVersion7();
        await DeliverFirmwareAsync(model, firmware, "1.2.0");
        (Guid connection, _) = await CreateConnectionProfileAsync();

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<DeviceModelConnectionResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceModelProfileByModelIdQueryCommand(model));
        Assert.False(loaded.IsError);
        Assert.Contains(loaded.Value.Value.Firmwares, item => item.FirmwareVersionId == firmware && item.ConnectionProfileId is null);

        // Something else moves the record after the panel loaded it.
        Assert.False((await dispatcher.SendVersionedAsync(
            new SetDefaultKeysCommand(new DeviceModelProfileId(profile), KeyA, null, null), loaded.Value.Version)).IsError);

        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", "http://localhost/dm/manufacturers");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.RenderComponentAsync<ProviderHost>(ParameterView.Empty);
            IDialogReference reference = await scope.ServiceProvider.GetRequiredService<IDialogService>().ShowAsync<SetFirmwareConnectionDialog>(
                "Set",
                new DialogParameters<SetFirmwareConnectionDialog>
                {
                    { dialog => dialog.ProfileId, profile },
                    { dialog => dialog.FirmwareVersionId, firmware },
                    { dialog => dialog.Version, loaded.Value.Version },
                });
            var dialog = (SetFirmwareConnectionDialog)reference.Dialog!;
            typeof(SetFirmwareConnectionDialog).GetField("connectionProfile", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(dialog, (Guid?)connection);

            await dialog.SaveAsync();

            Assert.False(reference.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.NotEqual(loaded.Value.Version, dialog.HeldVersion);

            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        using IServiceScope check = factory.Services.CreateScope();
        DeviceModelProfile stored = await check.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
            .GetByModelAsync(new DeviceModelReference(model)) ?? throw new InvalidOperationException("no profile");
        Assert.Equal(new ConnectionProfileId(connection), stored.ConnectionFor(new FirmwareVersionReference(firmware)));
    }

    [Fact]
    public async Task Model_without_profile_shows_not_opened()
    {
        (Guid manufacturer, Guid model) = await CatalogModelAsync();
        await RemoveModelProfileAsync(model);

        string html = await GetModelAsync(manufacturer, model);

        Assert.Contains("From Device Communication", html, StringComparison.Ordinal);
        Assert.Contains("Communication profile not opened yet. Until it opens", html, StringComparison.Ordinal);
        Assert.DoesNotContain("DeviceModelProfiles.NotOpened", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_without_model_profile_read_sees_no_panel()
    {
        (Guid manufacturer, Guid model) = await CatalogModelAsync();
        await OpenModelProfileAsync(model, DeviceStandardCode.Generic, null, null);
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        string html = await GetModelAsync(manufacturer, model, caller);

        Assert.DoesNotContain("From Device Communication", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Edit connection", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_default_key_hex_in_markup()
    {
        (Guid manufacturer, Guid model) = await CatalogModelAsync();
        await OpenModelProfileAsync(model, DeviceStandardCode.Generic, KeyA, KeyB);

        string html = await GetModelAsync(manufacturer, model);

        Assert.Contains("From Device Communication", html, StringComparison.Ordinal);
        Assert.DoesNotContain(KeyA, html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(KeyB, html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Edit_dialog_keeps_input_on_stale_version_then_saves()
    {
        (_, Guid model) = await CatalogModelAsync();
        Guid profile = await OpenModelProfileAsync(model, DeviceStandardCode.Generic, null, null);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<DeviceModelConnectionResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceModelProfileByModelIdQueryCommand(model));
        Assert.False(loaded.IsError);

        // Something else moves the record after the panel loaded it.
        ErrorOr<Versioned<SetDefaultKeysCommandResponse>> moved = await dispatcher.SendVersionedAsync(
            new SetDefaultKeysCommand(new DeviceModelProfileId(profile), KeyA, null, null), loaded.Value.Version);
        Assert.False(moved.IsError);

        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", "http://localhost/dm/manufacturers");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync<ProviderHost>(ParameterView.Empty);
            IDialogReference reference = await scope.ServiceProvider.GetRequiredService<IDialogService>().ShowAsync<EditModelConnectionDialog>(
                "Edit connection",
                new DialogParameters<EditModelConnectionDialog>
                {
                    { dialog => dialog.Record, loaded.Value.Value.Profile },
                    { dialog => dialog.Version, loaded.Value.Version },
                });
            var dialog = (EditModelConnectionDialog)reference.Dialog!;
            Assert.Contains("The system title of each device is entered by hand.", root.ToHtmlString(), StringComparison.Ordinal);

            // Through a callback, as the select does, so the dialog renders again: the help text follows the pick.
            await EventCallback.Factory.Create(dialog, () => typeof(EditModelConnectionDialog)
                .GetField("standard", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(dialog, Fid2Standard.StandardCode)).InvokeAsync();
            Assert.Contains("The system title of each device is derived from its name.", root.ToHtmlString(), StringComparison.Ordinal);
            Assert.DoesNotContain("The system title of each device is entered by hand.", root.ToHtmlString(), StringComparison.Ordinal);

            await dialog.SaveAsync();

            Assert.False(reference.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.NotEqual(loaded.Value.Version, dialog.HeldVersion);

            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        using IServiceScope check = factory.Services.CreateScope();
        DeviceModelProfile stored = await check.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
            .GetByModelAsync(new DeviceModelReference(model)) ?? throw new InvalidOperationException("no profile");
        Assert.Equal(Fid2Standard.StandardCode, stored.Standard);
    }

    [Fact]
    public async Task Model_table_shows_count_and_source()
    {
        (Guid manufacturer, Guid model) = await CatalogModelAsync();
        await OpenModelProfileAsync(model, DeviceStandardCode.Generic, null, null);
        var manual = Guid.CreateVersion7();
        var promoted = Guid.CreateVersion7();
        await DeliverFirmwareAsync(model, manual, "1.0.0");
        await DeliverFirmwareAsync(model, promoted, "1.1.0");
        await InsertListAsync(manual, promoted: false, 3);
        await InsertListAsync(promoted, promoted: true, 2);

        string html = await GetModelAsync(manufacturer, model);

        Assert.Contains("Object list", html, StringComparison.Ordinal);
        Assert.Contains("Objects: 3 · Manual", html, StringComparison.Ordinal);
        Assert.Contains("Objects: 2 · Promoted", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/dc/firmware-versions/{manual}/objects\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"/dc/firmware-versions/{promoted}/objects\"", html, StringComparison.Ordinal);
        Assert.Equal(2, CountOf(html, "data-object-list-action=\"open\""));
        Assert.DoesNotContain("data-object-list-action=\"create\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Model_table_shows_create_without_a_list()
    {
        (Guid manufacturer, Guid model) = await CatalogModelAsync();
        await OpenModelProfileAsync(model, DeviceStandardCode.Generic, null, null);
        var bare = Guid.CreateVersion7();
        await DeliverFirmwareAsync(model, bare, "4.0.0");
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(
            AuthorizationScope.RootId, ManufacturerPermissions.Read.Permission, DeviceModelProfilePermissions.Read.Permission);
        TestCaller editor = await tree.CreateGrantedCallerAsync(
            AuthorizationScope.RootId,
            ManufacturerPermissions.Read.Permission,
            DeviceModelProfilePermissions.Read.Permission,
            FirmwareObjectListPermissions.Update.Permission);

        string asEditor = await GetModelAsync(manufacturer, model, editor);
        string asReader = await GetModelAsync(manufacturer, model, reader);

        Assert.Contains("4.0.0", asEditor, StringComparison.Ordinal);
        Assert.Contains("data-object-list-action=\"create\"", asEditor, StringComparison.Ordinal);
        Assert.Contains($"href=\"/dc/firmware-versions/{bare}/objects\"", asEditor, StringComparison.Ordinal);
        Assert.DoesNotContain("objects ·", asEditor, StringComparison.Ordinal);
        Assert.Contains("4.0.0", asReader, StringComparison.Ordinal);
        Assert.DoesNotContain("data-object-list-action", asReader, StringComparison.Ordinal);
        Assert.DoesNotContain($"/dc/firmware-versions/{bare}/objects", asReader, StringComparison.Ordinal);
    }

    private async Task DeliverFirmwareAsync(Guid model, Guid firmware, string version)
        => await new DeviceManagementCopyTests(factory).DeliverAsync(
            "dm.firmware-version.added.v1",
            new FirmwareVersionAddedIntegrationEvent(Guid.CreateVersion7(), DateTime.UtcNow.AddMinutes(-5), firmware, model, version));

    private async Task InsertListAsync(Guid firmware, bool promoted, int count)
    {
        CosemObjectRow[] rows = [.. Enumerable.Range(0, count).Select(i => new CosemObjectRow(1, $"0-0:96.1.{i}.255", 0))];
        var id = new FirmwareVersionReference(firmware);
        FirmwareObjectList list = promoted
            ? FirmwareObjectList.Promote(id, new PromotedFrom(new DeviceProfileId(Guid.CreateVersion7()), "meter-1", DateTime.UtcNow), rows)
            : FirmwareObjectList.CreateEmpty(id);

        if (!promoted)
        {
            foreach (CosemObjectRow row in rows)
            {
                Assert.True(list.Add(row));
            }
        }

        using IServiceScope scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IFirmwareObjectListRepository>().Insert(list);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private static int CountOf(string html, string text)
    {
        int found = 0;

        for (int at = html.IndexOf(text, StringComparison.Ordinal); at >= 0; at = html.IndexOf(text, at + text.Length, StringComparison.Ordinal))
        {
            found++;
        }

        return found;
    }

    private async Task<(Guid Id, string Name)> CreateConnectionProfileAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        string name = $"fw-profile-{Guid.CreateVersion7()}";
        ErrorOr<CreateConnectionProfileCommandResponse> created = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(
            new CreateConnectionProfileCommand(
                new ConnectionProfileName(name), new ClientSap((ushort)RandomNumberGenerator.GetInt32(1000, 60000)), new ClientSystemTitle("SRGHES01"),
                new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), false));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        return (created.Value.Id, name);
    }

    private async Task SetFirmwareConnectionAsync(Guid model, Guid firmware, Guid connection)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<DeviceModelConnectionResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceModelProfileByModelIdQueryCommand(model));
        Assert.False(loaded.IsError);
        ErrorOr<Versioned<SetFirmwareConnectionCommandResponse>> set = await dispatcher.SendVersionedAsync(
            new SetFirmwareConnectionCommand(new DeviceModelProfileId(loaded.Value.Value.Profile.Id), new FirmwareVersionReference(firmware), new ConnectionProfileId(connection)),
            loaded.Value.Version);
        Assert.False(set.IsError, set.IsError ? set.FirstError.Description : string.Empty);
    }

    private async Task<(Guid Manufacturer, Guid Model)> CatalogModelAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");
        DeviceModelInternalId model = await CatalogSeed.ModelAsync(dispatcher, manufacturer, $"model-{marker}");

        return (manufacturer.Value, model.Value);
    }

    // DeviceManagement's model event opens the model's profile; the test sets the standard and default keys on that one.
    private async Task<Guid> OpenModelProfileAsync(Guid model, DeviceStandardCode standard, string? encryption, string? authentication)
    {
        await DeviceModelProfileCommandTests.WaitForModelProfileAsync(factory, model);

        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceModelProfileRepository repository = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
        DeviceModelProfile profile = await repository.GetByModelAsync(new DeviceModelReference(model))
            ?? throw new InvalidOperationException("no profile");
        profile.Update(standard, null);
        profile.SetDefaultKeys(KeyOf(encryption), KeyOf(authentication), null);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return profile.Id.Value;
    }

    private async Task RemoveModelProfileAsync(Guid model)
    {
        await DeviceModelProfileCommandTests.WaitForModelProfileAsync(factory, model);

        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceModelProfileRepository repository = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
        repository.Remove(await repository.GetByModelAsync(new DeviceModelReference(model)) ?? throw new InvalidOperationException("no profile"));
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    /// <summary>A live device profile on the model with its own keys, in the order encryption, authentication, master.</summary>
    private async Task OpenDeviceProfileAsync(Guid model, int ownKeys)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var profile = DeviceProfile.Open(
            new DeviceReference(Guid.CreateVersion7()), new DeviceModelReference(model), new LogicalDeviceName($"m-{Guid.CreateVersion7():N}"[..16]));
        profile.SetKeys(
            ownKeys > 0 ? NewKey() : null,
            ownKeys > 1 ? NewKey() : null,
            ownKeys > 2 ? NewKey() : null,
            model: null);
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));

    private static DeviceKey? KeyOf(string? hex) => hex is null ? null : new DeviceKey(Convert.FromHexString(hex));

    private async Task<string> GetModelAsync(Guid manufacturer, Guid model, IUserContext? caller = null)
    {
        await using WebApplicationFactory<Program> host = caller is null
            ? factory.WithWebHostBuilder(_ => { })
            : factory.WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services => services.AddSingleton<IUserContextFactory>(new FixedUserContextFactory(caller))));

        using HttpClient client = host.CreateClient();
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/dm/manufacturers/{manufacturer}/models/{model}", UriKind.Relative));
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"The model page answered {response.StatusCode}.");

        return html;
    }

    private sealed class FixedUserContextFactory(IUserContext caller) : IUserContextFactory
    {
        public IUserContext CreateUserContext() => caller;
    }

    private sealed class ProviderHost : ComponentBase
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
