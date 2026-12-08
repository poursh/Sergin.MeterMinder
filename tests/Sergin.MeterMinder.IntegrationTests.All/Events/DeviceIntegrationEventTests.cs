using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Events;

/// <summary>
/// DeviceManagement's first integration events: creating a device writes a <c>dm.device.created.v1</c> outbox
/// row and deleting one a <c>dm.device.deleted.v1</c> row, each in the save that changed the device.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceIntegrationEventTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task CreateDevice_WritesADeviceCreatedOutboxRow()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        DeviceModelInternalId modelId = await AddDeviceModelAsync(dispatcher, await CreateManufacturerAsync(dispatcher));
        Guid id = await CreateDeviceAsync(dispatcher, new DeviceId($"device-{Guid.CreateVersion7()}"), modelId);

        OutboxMessage row = Assert.Single(await ReadRowsAsync("dm.device.created.v1", id));
        Assert.Contains(modelId.Value.ToString(), row.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeleteDevice_WritesADeviceDeletedOutboxRow()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        DeviceModelInternalId modelId = await AddDeviceModelAsync(dispatcher, await CreateManufacturerAsync(dispatcher));
        Guid id = await CreateDeviceAsync(dispatcher, new DeviceId($"device-{Guid.CreateVersion7()}"), modelId);

        ErrorOr<DeleteDeviceCommandResponse> deleted =
            await dispatcher.SendAtDeviceVersionAsync(id, new DeleteDeviceCommand(new DeviceIntenralId(id)));
        Assert.False(deleted.IsError, deleted.IsError ? deleted.FirstError.Description : string.Empty);

        Assert.Single(await ReadRowsAsync("dm.device.deleted.v1", id));
    }

    private async Task<IReadOnlyList<OutboxMessage>> ReadRowsAsync(string type, Guid deviceId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceManagementDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceManagementDbContext>();

        List<OutboxMessage> rows = await context.Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.Type == type)
            .ToListAsync();

        return [.. rows.Where(row => row.Content.Contains(deviceId.ToString(), StringComparison.OrdinalIgnoreCase))];
    }

    private static async Task<ManufacturerId> CreateManufacturerAsync(ISerginDispatcher dispatcher)
    {
        ErrorOr<CreateManufacturerCommandResponse> created = await dispatcher.SendAsync(
            new CreateManufacturerCommand(new ManufacturerName($"manufacturer-{Guid.CreateVersion7()}"), Address: null));

        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
        return new ManufacturerId(created.Value.Id);
    }

    private static async Task<DeviceModelInternalId> AddDeviceModelAsync(ISerginDispatcher dispatcher, ManufacturerId manufacturerId)
    {
        ErrorOr<AddDeviceModelCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new AddDeviceModelCommand(manufacturerId, new DeviceModelName($"model-{Guid.CreateVersion7()}")));

        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);
        return new DeviceModelInternalId(added.Value.Id);
    }

    private static async Task<Guid> CreateDeviceAsync(ISerginDispatcher dispatcher, DeviceId deviceId, DeviceModelInternalId modelId)
    {
        ErrorOr<CreateDeviceCommandResponse> created = await dispatcher.SendAsync(new CreateDeviceCommand(deviceId, modelId));

        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
        return created.Value.Id;
    }
}
