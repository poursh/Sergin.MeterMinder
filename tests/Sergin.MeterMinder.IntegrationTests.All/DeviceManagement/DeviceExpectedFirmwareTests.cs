using System.Data.Common;
using Dapper;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Remove;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceManagement;

/// <summary>
/// A device may name the firmware version it is expected to run: a live version of its own model, kept as
/// dm.device.expected_firmware_id. Changing the device's model clears it; a version a device expects cannot be removed,
/// in any scope. Dispatched through ISerginDispatcher, as a Blazor page does.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceExpectedFirmwareTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Set_expected_firmware_of_own_model_succeeds()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (_, _, Guid firmware, Guid device) = await SetUpAsync(dispatcher);

        Assert.False((await SetAsync(dispatcher, device, firmware)).IsError);

        Assert.Equal(firmware, (await GetAsync(dispatcher, device)).ExpectedFirmwareId);
    }

    [Fact]
    public async Task Set_firmware_of_other_model_is_refused()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, _, _, Guid device) = await SetUpAsync(dispatcher);
        DeviceModelInternalId other = await AddModelAsync(dispatcher, manufacturer);
        Guid foreign = await AddFirmwareAsync(dispatcher, manufacturer, other, "9.9");

        ErrorOr<SetDeviceExpectedFirmwareCommandResponse> result = await SetAsync(dispatcher, device, foreign);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Null((await GetAsync(dispatcher, device)).ExpectedFirmwareId);
    }

    [Fact]
    public async Task Set_null_clears()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (_, _, Guid firmware, Guid device) = await SetUpAsync(dispatcher);
        await SetAsync(dispatcher, device, firmware);

        Assert.False((await SetAsync(dispatcher, device, null)).IsError);

        Assert.Null((await GetAsync(dispatcher, device)).ExpectedFirmwareId);
    }

    [Fact]
    public async Task Changing_model_clears_expected_firmware()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, _, Guid firmware, Guid device) = await SetUpAsync(dispatcher);
        await SetAsync(dispatcher, device, firmware);
        DeviceModelInternalId other = await AddModelAsync(dispatcher, manufacturer);
        DeviceQueryResponse before = await GetAsync(dispatcher, device);

        ErrorOr<UpdateDeviceCommandResponse> updated = await dispatcher.SendAtDeviceVersionAsync(
            device, new UpdateDeviceCommand(new DeviceIntenralId(device), new DeviceId(before.DeviceId), other));
        Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);

        Assert.Null((await GetAsync(dispatcher, device)).ExpectedFirmwareId);
        OutboxMessage row = Assert.Single(await ReadRowsAsync("dm.device.updated.v1", device.ToString()));
        Assert.Contains("\"expectedFirmwareId\":null", row.Content.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Set_publishes_expected_firmware_set_event()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (_, _, Guid firmware, Guid device) = await SetUpAsync(dispatcher);

        await SetAsync(dispatcher, device, firmware);

        OutboxMessage row = Assert.Single(await ReadRowsAsync("dm.device.expected-firmware-set.v1", device.ToString()));
        Assert.Contains(firmware.ToString(), row.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Remove_version_expected_by_device_in_other_scope_is_refused()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model, Guid firmware, Guid device) = await SetUpAsync(dispatcher);
        await SetAsync(dispatcher, device, firmware);

        // Move the device out of the caller's reach: the in-use check must still see it.
        using (IServiceScope writing = factory.Services.CreateScope())
        {
            using DbConnection connection = await writing.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
            await connection.ExecuteAsync("UPDATE dm.device SET scope_id = @scope WHERE id = @id", new { scope = Guid.CreateVersion7(), id = device });
        }

        ErrorOr<RemoveFirmwareVersionCommandResponse> removed = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new RemoveFirmwareVersionCommand(manufacturer, model, new FirmwareVersionId(firmware)));

        Assert.True(removed.IsError);
        Assert.Equal(ErrorType.Validation, removed.FirstError.Type);
        FirmwareVersionListItem item = Assert.Single(await ListAsync(dispatcher, manufacturer, model));
        Assert.Equal(1, item.DevicesExpecting);
    }

    [Fact]
    public async Task Detail_returns_expected_version_text_and_date()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model, _, Guid device) = await SetUpAsync(dispatcher);
        Guid dated = await AddFirmwareAsync(dispatcher, manufacturer, model, "2.0.1", new DateOnly(2026, 5, 6));
        await SetAsync(dispatcher, device, dated);

        DeviceQueryResponse detail = await GetAsync(dispatcher, device);

        Assert.Equal(dated, detail.ExpectedFirmwareId);
        Assert.Equal("2.0.1", detail.ExpectedFirmwareVersion);
        Assert.Equal(new DateOnly(2026, 5, 6), detail.ExpectedFirmwareReleaseDate);
    }

    private async Task<IReadOnlyList<OutboxMessage>> ReadRowsAsync(string type, string contains)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceManagementDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceManagementDbContext>();

        List<OutboxMessage> rows = await context.Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.Type == type)
            .ToListAsync();

        return [.. rows.Where(row => row.Content.Contains(contains, StringComparison.OrdinalIgnoreCase))];
    }

    private static async Task<(ManufacturerId Manufacturer, DeviceModelInternalId Model, Guid Firmware, Guid Device)> SetUpAsync(
        ISerginDispatcher dispatcher)
    {
        ErrorOr<CreateManufacturerCommandResponse> created = await dispatcher.SendAsync(
            new CreateManufacturerCommand(new ManufacturerName($"manufacturer-{Guid.CreateVersion7()}"), Address: null));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
        ManufacturerId manufacturer = new(created.Value.Id);

        DeviceModelInternalId model = await AddModelAsync(dispatcher, manufacturer);
        Guid firmware = await AddFirmwareAsync(dispatcher, manufacturer, model, "1.0.0");

        ErrorOr<CreateDeviceCommandResponse> device = await dispatcher.SendAsync(
            new CreateDeviceCommand(new DeviceId($"device-{Guid.CreateVersion7()}"), model));
        Assert.False(device.IsError, device.IsError ? device.FirstError.Description : string.Empty);

        return (manufacturer, model, firmware, device.Value.Id);
    }

    private static async Task<DeviceModelInternalId> AddModelAsync(ISerginDispatcher dispatcher, ManufacturerId manufacturer)
    {
        ErrorOr<AddDeviceModelCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new AddDeviceModelCommand(manufacturer, new DeviceModelName($"model-{Guid.CreateVersion7()}")));
        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);

        return new DeviceModelInternalId(added.Value.Id);
    }

    private static async Task<Guid> AddFirmwareAsync(
        ISerginDispatcher dispatcher, ManufacturerId manufacturer, DeviceModelInternalId model, string version, DateOnly? releaseDate = null)
    {
        ErrorOr<AddFirmwareVersionCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value,
            new AddFirmwareVersionCommand(manufacturer, model, new FirmwareVersionText(version), releaseDate, Note: null));
        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);

        return added.Value.Id;
    }

    private static Task<ErrorOr<SetDeviceExpectedFirmwareCommandResponse>> SetAsync(
        ISerginDispatcher dispatcher, Guid device, Guid? firmware) =>
        dispatcher.SendAtDeviceVersionAsync(
            device,
            new SetDeviceExpectedFirmwareCommand(new DeviceIntenralId(device), firmware is null ? null : new FirmwareVersionId(firmware.Value)));

    private static async Task<DeviceQueryResponse> GetAsync(ISerginDispatcher dispatcher, Guid device)
    {
        ErrorOr<DeviceQueryResponse> detail = await dispatcher.SendAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(device)));
        Assert.False(detail.IsError, detail.IsError ? detail.FirstError.Description : string.Empty);

        return detail.Value;
    }

    private static async Task<IReadOnlyList<FirmwareVersionListItem>> ListAsync(
        ISerginDispatcher dispatcher, ManufacturerId manufacturer, DeviceModelInternalId model)
    {
        ErrorOr<IReadOnlyList<FirmwareVersionListItem>> list =
            await dispatcher.SendAsync(new GetFirmwareVersionListQueryCommand(manufacturer, model));
        Assert.False(list.IsError, list.IsError ? list.FirstError.Description : string.Empty);

        return list.Value;
    }
}
