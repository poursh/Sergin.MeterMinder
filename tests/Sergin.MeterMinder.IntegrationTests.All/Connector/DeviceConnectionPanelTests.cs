using System.Net;
using System.Reflection;
using ErrorOr;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetByDevice;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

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
        (_, Guid device) = await OpenOnModelAsync(name, DeviceStandardCode.Fid2, encryptionDefault: ModelKeyA);

        string html = await GetDeviceAsync(device);

        Assert.Contains("Connection", html, StringComparison.Ordinal);
        Assert.Contains("From Connector", html, StringComparison.Ordinal);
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

        Assert.Contains("From Connector", html, StringComparison.Ordinal);
        Assert.Contains("Pending", html, StringComparison.Ordinal);
        Assert.Contains("No name", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Device_without_profile_shows_not_opened()
    {
        Guid device = await new DeviceProfileCommandTests(factory).ReachableDeviceAsync();

        string html = await GetDeviceAsync(device);

        Assert.Contains("Connector profile not opened yet", html, StringComparison.Ordinal);
        Assert.DoesNotContain("DeviceProfiles.NotOpened", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_without_cn_read_sees_no_panel()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        string html = await GetDeviceAsync(device, caller);

        Assert.DoesNotContain("From Connector", html, StringComparison.Ordinal);
        Assert.DoesNotContain("You may not see Connector settings", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_with_cn_read_only_on_other_scope_sees_not_permitted()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid role = await tree.CreateRoleAsync(
            tree.South, $"panel-{Guid.CreateVersion7():N}"[..20], inheritable: true, DeviceProfilePermissions.Read.Permission);
        Assert.False((await tree.AssignAsync(caller.Id.Value, role, tree.South, includeSubtree: true)).IsError);

        string html = await GetDeviceAsync(device, caller);

        Assert.Contains("You may not see Connector settings in this scope.", html, StringComparison.Ordinal);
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

        Assert.Contains("From Connector", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Edit connection", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Set keys", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Clear connection profile", html, StringComparison.Ordinal);
        Assert.Contains("History", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_key_hex_in_markup()
    {
        (Guid profile, Guid device) = await OpenOnModelAsync(
            DeviceProfileCommandTests.UniqueFid2Name(), DeviceStandardCode.Fid2, ModelKeyA, ModelKeyB, ModelKeyC);
        await new DeviceProfileCommandTests(factory).SetKeysAsync(profile, OwnKey, null, null);

        string html = await GetDeviceAsync(device);

        Assert.Contains("From Connector", html, StringComparison.Ordinal);
        foreach (string key in new[] { ModelKeyA, ModelKeyB, ModelKeyC, OwnKey })
        {
            Assert.DoesNotContain(key, html, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Set_keys_from_panel_passes_loaded_version()
    {
        (Guid profile, Guid device) = await OpenOnModelAsync(DeviceProfileCommandTests.UniqueFid2Name(), DeviceStandardCode.Fid2);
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
        (Guid profile, Guid device) = await OpenOnModelAsync(DeviceProfileCommandTests.UniqueFid2Name(), DeviceStandardCode.Fid2);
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

    /// <summary>A model profile with the given default keys and a device profile on it for a device the development user reaches.</summary>
    private async Task<(Guid Profile, Guid Device)> OpenOnModelAsync(
        string? name,
        DeviceStandardCode standard,
        string? encryptionDefault = null,
        string? authenticationDefault = null,
        string? masterDefault = null)
    {
        Guid device = await new DeviceProfileCommandTests(factory).ReachableDeviceAsync();

        using IServiceScope scope = factory.Services.CreateScope();
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        var model = DeviceModelProfile.Open(modelId, standard);
        model.SetDefaultKeys(KeyOf(encryptionDefault), KeyOf(authenticationDefault), KeyOf(masterDefault));
        scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(model);
        var profile = DeviceProfile.Open(new DeviceReference(device), modelId, name is null ? null : new LogicalDeviceName(name));
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();

        return (profile.Id.Value, device);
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
