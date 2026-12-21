using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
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
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Manufacturers.DeviceModels.Components;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.MeterMinder.IntegrationTests.All.Lists;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceManagement;

/// <summary>
/// The Firmware versions panel DeviceManagement adds to a device model's page: versions newest first with how many devices
/// expect each, Remove off while one does, the Add and Edit dialog's stale-version behaviour, and no write actions without the
/// right to update manufacturers.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class FirmwareVersionsPanelTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Model_page_lists_versions_newest_first_with_devices_expecting()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CatalogModelAsync();
        await AddAsync(manufacturer, model, "1.0.0", new DateOnly(2025, 12, 1));
        Guid middle = await AddAsync(manufacturer, model, "1.1.0", new DateOnly(2026, 6, 14));
        await AddAsync(manufacturer, model, "1.2.0", new DateOnly(2026, 11, 2));
        await ExpectAsync(model, middle, devices: 2);

        string html = await GetModelAsync(manufacturer, model);

        Assert.Contains("Firmware versions", html, StringComparison.Ordinal);
        Assert.Contains("Devices expecting it", html, StringComparison.Ordinal);
        Assert.Contains("Add firmware version", html, StringComparison.Ordinal);
        int newest = html.IndexOf(">1.2.0<", StringComparison.Ordinal);
        int second = html.IndexOf(">1.1.0<", StringComparison.Ordinal);
        int oldest = html.IndexOf(">1.0.0<", StringComparison.Ordinal);
        Assert.True(newest > 0 && newest < second && second < oldest, "versions are listed newest first");
        Assert.Matches(new Regex(@"(?s)>1\.1\.0</td>.*?text-align: end[^>]*>\s*2\s*</td>"), html);
        Assert.Matches(new Regex(@"(?s)>1\.0\.0</td>.*?text-align: end[^>]*>\s*0\s*</td>"), html);
    }

    [Fact]
    public async Task Remove_is_disabled_while_a_device_expects_the_version()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CatalogModelAsync();
        Guid used = await AddAsync(manufacturer, model, "3.0.0", null);
        await AddAsync(manufacturer, model, "3.1.0", null);
        await ExpectAsync(model, used, devices: 1);

        string html = await GetModelAsync(manufacturer, model);

        Match inUse = Regex.Match(html, """<button[^>]*aria-label="Remove 3\.0\.0"[^>]*>""");
        Match free = Regex.Match(html, """<button[^>]*aria-label="Remove 3\.1\.0"[^>]*>""");
        Assert.True(inUse.Success && free.Success, "both rows have a Remove button");
        Assert.Contains("disabled", inUse.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("disabled", free.Value, StringComparison.Ordinal);
        Assert.Contains("Remove is off while a device in any scope expects the version.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_without_manufacturer_update_sees_the_versions_but_no_write_actions()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CatalogModelAsync();
        await AddAsync(manufacturer, model, "4.0.0", null);
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, ManufacturerPermissions.Read.Permission);

        string html = await GetModelAsync(manufacturer, model, caller);

        Assert.Contains("Firmware versions", html, StringComparison.Ordinal);
        Assert.Contains(">4.0.0<", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Add firmware version", html, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-label=\"Edit 4.0.0\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-label=\"Remove 4.0.0\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_with_manufacturer_update_sees_the_write_actions()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CatalogModelAsync();
        await AddAsync(manufacturer, model, "4.1.0", null);
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, ManufacturerPermissions.Read.Permission, ManufacturerPermissions.Update.Permission);

        string html = await GetModelAsync(manufacturer, model, caller);

        Assert.Contains("Add firmware version", html, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Edit 4.1.0\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Add_dialog_keeps_input_on_stale_version_then_saves()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CatalogModelAsync();
        Versioned<ManufacturerQueryResponse> loaded = await LoadManufacturerAsync(manufacturer);

        // Something else moves the manufacturer after the panel loaded it.
        await AddAsync(manufacturer, model, "5.0.0", null);

        await RunDialogAsync(manufacturer, model, record: null, loaded.Version, async (dialog, reference) =>
        {
            Set(dialog, "version", "5.1.0");
            Set(dialog, "releaseDate", (DateTime?)new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Unspecified));
            Set(dialog, "note", "typed note");

            await dialog.SaveAsync();

            Assert.False(reference.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.NotEqual(loaded.Version, dialog.HeldVersion);
            Assert.Equal("5.1.0", Get(dialog, "version"));
            Assert.Equal("typed note", Get(dialog, "note"));
            Assert.True((bool)Get(dialog, "changed")!, "the dialog says the manufacturer changed");

            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        FirmwareVersionListItem stored = Assert.Single(await ListAsync(manufacturer, model), item => item.Version == "5.1.0");
        Assert.Equal(new DateOnly(2026, 7, 1), stored.ReleaseDate);
        Assert.Equal("typed note", stored.Note);
    }

    [Fact]
    public async Task Edit_dialog_keeps_input_on_stale_version_then_saves()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CatalogModelAsync();
        Guid id = await AddAsync(manufacturer, model, "6.0.0", new DateOnly(2026, 1, 1));
        FirmwareVersionListItem record = Assert.Single(await ListAsync(manufacturer, model));
        Versioned<ManufacturerQueryResponse> loaded = await LoadManufacturerAsync(manufacturer);
        await AddAsync(manufacturer, model, "6.1.0", null);

        await RunDialogAsync(manufacturer, model, record, loaded.Version, async (dialog, reference) =>
        {
            Assert.Equal("6.0.0", Get(dialog, "version"));
            Set(dialog, "version", "6.0.1");

            await dialog.SaveAsync();

            Assert.False(reference.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.NotEqual(loaded.Version, dialog.HeldVersion);
            Assert.Equal("6.0.1", Get(dialog, "version"));

            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        Assert.Equal("6.0.1", Assert.Single(await ListAsync(manufacturer, model), item => item.Id == id).Version);
    }

    [Fact]
    public async Task Add_dialog_refuses_a_duplicate_version_and_stays_open()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CatalogModelAsync();
        await AddAsync(manufacturer, model, "7.0.0", null);
        Versioned<ManufacturerQueryResponse> loaded = await LoadManufacturerAsync(manufacturer);

        await RunDialogAsync(manufacturer, model, record: null, loaded.Version, async (dialog, reference) =>
        {
            Set(dialog, "version", "7.0.0");

            await dialog.SaveAsync();

            Assert.False(reference.Result.IsCompleted, "a refusal keeps the dialog open");
            Assert.Single(await ListAsync(manufacturer, model));
        });
    }

    private static void Set(object target, string field, object? value) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    private static object? Get(object target, string field) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target);

    private async Task RunDialogAsync(
        ManufacturerId manufacturer,
        DeviceModelInternalId model,
        FirmwareVersionListItem? record,
        RowVersion version,
        Func<FirmwareVersionDialog, IDialogReference, Task> act)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", "http://localhost/dm/manufacturers");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.RenderComponentAsync<ProviderHost>(ParameterView.Empty);
            IDialogReference reference = await scope.ServiceProvider.GetRequiredService<IDialogService>().ShowAsync<FirmwareVersionDialog>(
                "Firmware version",
                new DialogParameters<FirmwareVersionDialog>
                {
                    { dialog => dialog.ManufacturerId, manufacturer },
                    { dialog => dialog.DeviceModelId, model },
                    { dialog => dialog.Record, record },
                    { dialog => dialog.ManufacturerVersion, version },
                });

            await act((FirmwareVersionDialog)reference.Dialog!, reference);
        });
    }

    private async Task<(ManufacturerId Manufacturer, DeviceModelInternalId Model)> CatalogModelAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");

        return (manufacturer, await CatalogSeed.ModelAsync(dispatcher, manufacturer, $"model-{marker}"));
    }

    private async Task<Guid> AddAsync(ManufacturerId manufacturer, DeviceModelInternalId model, string version, DateOnly? date)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<AddFirmwareVersionCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new AddFirmwareVersionCommand(manufacturer, model, new FirmwareVersionText(version), date, Note: null));
        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);

        return added.Value.Id;
    }

    private async Task ExpectAsync(DeviceModelInternalId model, Guid firmware, int devices)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        for (int index = 0; index < devices; index++)
        {
            Guid device = await CatalogSeed.DeviceAsync(dispatcher, $"d-{CatalogSeed.Marker()}", model);
            ErrorOr<SetDeviceExpectedFirmwareCommandResponse> set = await dispatcher.SendAtDeviceVersionAsync(
                device, new SetDeviceExpectedFirmwareCommand(new DeviceIntenralId(device), new FirmwareVersionId(firmware)));
            Assert.False(set.IsError, set.IsError ? set.FirstError.Description : string.Empty);
        }
    }

    private async Task<Versioned<ManufacturerQueryResponse>> LoadManufacturerAsync(ManufacturerId manufacturer)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<Versioned<ManufacturerQueryResponse>> loaded = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetManufacturerByIdQueryCommand(manufacturer));
        Assert.False(loaded.IsError);

        return loaded.Value;
    }

    private async Task<IReadOnlyList<FirmwareVersionListItem>> ListAsync(ManufacturerId manufacturer, DeviceModelInternalId model)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<IReadOnlyList<FirmwareVersionListItem>> list = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAsync(new GetFirmwareVersionListQueryCommand(manufacturer, model));
        Assert.False(list.IsError);

        return list.Value;
    }

    private async Task<string> GetModelAsync(ManufacturerId manufacturer, DeviceModelInternalId model, IUserContext? caller = null)
    {
        await using WebApplicationFactory<Program> host = caller is null
            ? factory.WithWebHostBuilder(_ => { })
            : factory.WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services => services.AddSingleton<IUserContextFactory>(new FixedUserContextFactory(caller))));

        using HttpClient client = host.CreateClient();
        using HttpResponseMessage response = await client.GetAsync(new Uri($"/dm/manufacturers/{manufacturer.Value}/models/{model.Value}", UriKind.Relative));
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
