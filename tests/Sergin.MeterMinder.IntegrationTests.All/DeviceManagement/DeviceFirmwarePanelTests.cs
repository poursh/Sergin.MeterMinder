using System.Data.Common;
using System.Net;
using System.Reflection;
using Dapper;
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
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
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
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceManagement;

/// <summary>
/// The Firmware panel DeviceManagement adds to a device's page: the expected firmware with its release date, the reported
/// firmware with its read time and the state chip, and the Set expected firmware dialog that offers only the device's
/// model's versions, saves, and keeps its choice on a stale version. No write action without the right to update the device.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceFirmwarePanelTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Device_page_shows_expected_reported_and_state()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model, Guid device) = await DeviceOnModelAsync();
        await AddFirmwareAsync(manufacturer, model, "1.1.0", new DateOnly(2026, 6, 14));
        Guid expected = await AddFirmwareAsync(manufacturer, model, "1.2.0", new DateOnly(2026, 11, 2));
        await SetExpectedAsync(device, expected);
        await ReportAsync(device, "1.1.0", new DateTime(2026, 12, 20, 14, 32, 0, DateTimeKind.Utc));

        string html = await GetDeviceAsync(device);

        Assert.Contains("Expected firmware", html, StringComparison.Ordinal);
        Assert.Contains("1.2.0 · released", html, StringComparison.Ordinal);
        Assert.Contains("Reported firmware", html, StringComparison.Ordinal);
        Assert.Contains("1.1.0 · since", html, StringComparison.Ordinal);
        Assert.Contains("Differs", html, StringComparison.Ordinal);
        Assert.Contains("Set expected firmware", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Device_without_expected_or_reported_firmware_says_so()
    {
        (_, _, Guid device) = await DeviceOnModelAsync();

        string html = await GetDeviceAsync(device);

        Assert.Contains("Expected firmware", html, StringComparison.Ordinal);
        Assert.Contains("Not set", html, StringComparison.Ordinal);
        Assert.Contains("Not reported", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_without_device_update_sees_the_firmware_but_no_write_action()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (ManufacturerId manufacturer, DeviceModelInternalId model, Guid device) = await DeviceOnModelAsync(tree.Feeder1);
        Guid expected = await AddFirmwareAsync(manufacturer, model, "8.0.0", null);
        await SetExpectedAsync(device, expected);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        string html = await GetDeviceAsync(device, caller);

        Assert.Contains("Expected firmware", html, StringComparison.Ordinal);
        Assert.Contains("8.0.0", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Set expected firmware", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Caller_with_device_update_sees_the_write_action()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, _, Guid device) = await DeviceOnModelAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, RbacScenario.Update);

        string html = await GetDeviceAsync(device, caller);

        Assert.Contains("Set expected firmware", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Set_dialog_offers_only_the_models_versions_and_saves()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model, Guid device) = await DeviceOnModelAsync();
        Guid own = await AddFirmwareAsync(manufacturer, model, "2.0.0", null);
        DeviceModelInternalId other = await AddModelAsync(manufacturer);
        await AddFirmwareAsync(manufacturer, other, "9.9.9", null);
        Versioned<DeviceQueryResponse> loaded = await LoadDeviceAsync(device);

        await RunDialogAsync(loaded, async (dialog, reference) =>
        {
            var options = (IReadOnlyList<FirmwareVersionListItem>)Get(dialog, "options")!;
            Assert.Equal(["2.0.0"], options.Select(option => option.Version));

            Set(dialog, "selected", own);
            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        Assert.Equal(own, (await LoadDeviceAsync(device)).Value.ExpectedFirmwareId);
    }

    [Fact]
    public async Task Set_dialog_keeps_its_choice_on_stale_version_then_saves()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model, Guid device) = await DeviceOnModelAsync();
        Guid first = await AddFirmwareAsync(manufacturer, model, "3.0.0", null);
        Guid second = await AddFirmwareAsync(manufacturer, model, "3.1.0", null);
        Versioned<DeviceQueryResponse> loaded = await LoadDeviceAsync(device);

        // Something else moves the device after the panel loaded it.
        await SetExpectedAsync(device, first);

        await RunDialogAsync(loaded, async (dialog, reference) =>
        {
            Set(dialog, "selected", second);

            await dialog.SaveAsync();

            Assert.False(reference.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.NotEqual(loaded.Version, dialog.HeldVersion);
            Assert.Equal(second, Get(dialog, "selected"));
            Assert.True((bool)Get(dialog, "changed")!, "the dialog says the device changed");

            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        Assert.Equal(second, (await LoadDeviceAsync(device)).Value.ExpectedFirmwareId);
    }

    [Fact]
    public async Task Set_dialog_not_set_clears_the_expected_firmware()
    {
        (ManufacturerId manufacturer, DeviceModelInternalId model, Guid device) = await DeviceOnModelAsync();
        await SetExpectedAsync(device, await AddFirmwareAsync(manufacturer, model, "4.0.0", null));
        Versioned<DeviceQueryResponse> loaded = await LoadDeviceAsync(device);

        await RunDialogAsync(loaded, async (dialog, reference) =>
        {
            Assert.NotEqual(SetExpectedFirmwareDialog.NotSet, (Guid)Get(dialog, "selected")!);
            Set(dialog, "selected", SetExpectedFirmwareDialog.NotSet);
            await dialog.SaveAsync();

            Assert.False((await reference.Result)!.Canceled);
        });

        Assert.Null((await LoadDeviceAsync(device)).Value.ExpectedFirmwareId);
    }

    // "Not set" is a real choice of the select (Guid.Empty), so a device with nothing expected opens on it.
    [Fact]
    public async Task Set_dialog_opens_on_not_set_when_nothing_is_expected()
    {
        (_, _, Guid device) = await DeviceOnModelAsync();
        Versioned<DeviceQueryResponse> loaded = await LoadDeviceAsync(device);

        await RunDialogAsync(loaded, (dialog, _) =>
        {
            Assert.Equal(SetExpectedFirmwareDialog.NotSet, Get(dialog, "selected"));
            return Task.CompletedTask;
        });
    }

    private static void Set(object target, string field, object? value) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    private static object? Get(object target, string field) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target);

    private async Task RunDialogAsync(Versioned<DeviceQueryResponse> loaded, Func<SetExpectedFirmwareDialog, IDialogReference, Task> act)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", "http://localhost/dm/devices");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.RenderComponentAsync<ProviderHost>(ParameterView.Empty);
            IDialogReference reference = await scope.ServiceProvider.GetRequiredService<IDialogService>().ShowAsync<SetExpectedFirmwareDialog>(
                "Set expected firmware",
                new DialogParameters<SetExpectedFirmwareDialog>
                {
                    { dialog => dialog.Device, loaded.Value },
                    { dialog => dialog.DeviceVersion, loaded.Version },
                });

            await act((SetExpectedFirmwareDialog)reference.Dialog!, reference);
        });
    }

    private async Task<DeviceModelInternalId> AddModelAsync(ManufacturerId manufacturer)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await CatalogSeed.ModelAsync(
            scope.ServiceProvider.GetRequiredService<ISerginDispatcher>(), manufacturer, $"other-{CatalogSeed.Marker()}");
    }

    // A model with a device on it, created in the given scope (the root when none).
    private async Task<(ManufacturerId Manufacturer, DeviceModelInternalId Model, Guid Device)> DeviceOnModelAsync(Guid? scopeId = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        if (scopeId is { } scopeValue)
        {
            scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scopeValue);
        }

        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");
        DeviceModelInternalId model = await CatalogSeed.ModelAsync(dispatcher, manufacturer, $"model-{marker}");
        Guid device = await CatalogSeed.DeviceAsync(dispatcher, $"d-{marker}", model);

        return (manufacturer, model, device);
    }

    private async Task<Guid> AddFirmwareAsync(ManufacturerId manufacturer, DeviceModelInternalId model, string version, DateOnly? date)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<AddFirmwareVersionCommandResponse> added = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAtManufacturerVersionAsync(
                manufacturer.Value, new AddFirmwareVersionCommand(manufacturer, model, new FirmwareVersionText(version), date, Note: null));
        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);

        return added.Value.Id;
    }

    private async Task SetExpectedAsync(Guid device, Guid firmware)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<SetDeviceExpectedFirmwareCommandResponse> set = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAtDeviceVersionAsync(
                device, new SetDeviceExpectedFirmwareCommand(new DeviceIntenralId(device), new FirmwareVersionId(firmware)));
        Assert.False(set.IsError, set.IsError ? set.FirstError.Description : string.Empty);
    }

    private async Task<Versioned<DeviceQueryResponse>> LoadDeviceAsync(Guid device)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<Versioned<DeviceQueryResponse>> loaded = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(device)));
        Assert.False(loaded.IsError);

        return loaded.Value;
    }

    private async Task ReportAsync(Guid device, string firmware, DateTime at)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(
            """
            INSERT INTO dm.device_firmware_report (device_id, firmware, read_at_utc, source_occurred_at_utc)
            VALUES (@device, @firmware, @at, @at)
            ON CONFLICT (device_id) DO UPDATE SET firmware = EXCLUDED.firmware, read_at_utc = EXCLUDED.read_at_utc,
                source_occurred_at_utc = EXCLUDED.source_occurred_at_utc
            """,
            new { device, firmware, at });
    }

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
