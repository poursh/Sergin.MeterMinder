using System.Net;
using System.Reflection;
using System.Security.Cryptography;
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
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.SetKeys;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceModelProfiles.Components;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Lists;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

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
        await OpenModelProfileAsync(model, DeviceStandardCode.Fid2, KeyA, KeyB);
        await OpenDeviceProfileAsync(model, ownKeys: 0);
        await OpenDeviceProfileAsync(model, ownKeys: 1);
        await OpenDeviceProfileAsync(model, ownKeys: 3);

        string html = await GetModelAsync(manufacturer, model);

        Assert.Contains("From Connector", html, StringComparison.Ordinal);
        Assert.Contains("FID2", html, StringComparison.Ordinal);
        Assert.Contains("2 of 3 devices inherit these keys", html, StringComparison.Ordinal);
        Assert.Contains("Edit connection", html, StringComparison.Ordinal);
        Assert.Contains("Set default keys", html, StringComparison.Ordinal);
        Assert.Contains("History", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Model_without_profile_shows_not_opened()
    {
        (Guid manufacturer, Guid model) = await CatalogModelAsync();
        await RemoveModelProfileAsync(model);

        string html = await GetModelAsync(manufacturer, model);

        Assert.Contains("From Connector", html, StringComparison.Ordinal);
        Assert.Contains("Connector profile not opened yet. Until it opens", html, StringComparison.Ordinal);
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

        Assert.DoesNotContain("From Connector", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Edit connection", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_default_key_hex_in_markup()
    {
        (Guid manufacturer, Guid model) = await CatalogModelAsync();
        await OpenModelProfileAsync(model, DeviceStandardCode.Generic, KeyA, KeyB);

        string html = await GetModelAsync(manufacturer, model);

        Assert.Contains("From Connector", html, StringComparison.Ordinal);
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
            await renderer.RenderComponentAsync<ProviderHost>(ParameterView.Empty);
            IDialogReference reference = await scope.ServiceProvider.GetRequiredService<IDialogService>().ShowAsync<EditModelConnectionDialog>(
                "Edit connection",
                new DialogParameters<EditModelConnectionDialog>
                {
                    { dialog => dialog.Record, loaded.Value.Value.Profile },
                    { dialog => dialog.Version, loaded.Value.Version },
                });
            var dialog = (EditModelConnectionDialog)reference.Dialog!;
            typeof(EditModelConnectionDialog).GetField("standard", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(dialog, DeviceStandardCode.Fid2);

            await dialog.SaveAsync();

            Assert.False(reference.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.NotEqual(loaded.Value.Version, dialog.HeldVersion);

            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        using IServiceScope check = factory.Services.CreateScope();
        DeviceModelProfile stored = await check.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
            .GetByModelAsync(new DeviceModelReference(model)) ?? throw new InvalidOperationException("no profile");
        Assert.Equal(DeviceStandardCode.Fid2, stored.Standard);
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
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();

        return profile.Id.Value;
    }

    private async Task RemoveModelProfileAsync(Guid model)
    {
        await DeviceModelProfileCommandTests.WaitForModelProfileAsync(factory, model);

        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceModelProfileRepository repository = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
        repository.Remove(await repository.GetByModelAsync(new DeviceModelReference(model)) ?? throw new InvalidOperationException("no profile"));
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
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
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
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
