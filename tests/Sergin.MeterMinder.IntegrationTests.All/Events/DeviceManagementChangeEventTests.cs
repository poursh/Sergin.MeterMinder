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
/// DeviceManagement publishes what the Connector copies: a device update, a model added, renamed or removed (one per model
/// when its manufacturer is deleted) and a manufacturer update, each as an outbox row in the save that made the change.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceManagementChangeEventTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task UpdateDevice_WritesADeviceUpdatedRow()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        DeviceModelInternalId modelId = await AddDeviceModelAsync(dispatcher, await CreateManufacturerAsync(dispatcher));
        Guid id = await CreateDeviceAsync(dispatcher, new DeviceId($"device-{Guid.CreateVersion7()}"), modelId);
        string newText = $"renamed-{Guid.CreateVersion7()}";

        ErrorOr<UpdateDeviceCommandResponse> updated = await dispatcher.SendAtDeviceVersionAsync(
            id, new UpdateDeviceCommand(new DeviceIntenralId(id), new DeviceId(newText), modelId));
        Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);

        OutboxMessage row = Assert.Single(await ReadRowsAsync("dm.device.updated.v1", id.ToString()));
        Assert.Contains(newText, row.Content, StringComparison.Ordinal);
        Assert.Contains(modelId.Value.ToString(), row.Content, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AddDeviceModel_WritesAnAddedRow_WithTheManufacturerName()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string manufacturerName = $"manufacturer-{Guid.CreateVersion7()}";
        ManufacturerId manufacturerId = await CreateManufacturerAsync(dispatcher, manufacturerName);

        DeviceModelInternalId modelId = await AddDeviceModelAsync(dispatcher, manufacturerId);

        OutboxMessage row = Assert.Single(await ReadRowsAsync("dm.device-model.added.v1", modelId.Value.ToString()));
        Assert.Contains(manufacturerName, row.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameDeviceModel_WritesARenamedRow()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ManufacturerId manufacturerId = await CreateManufacturerAsync(dispatcher);
        DeviceModelInternalId modelId = await AddDeviceModelAsync(dispatcher, manufacturerId);
        string newName = $"model-{Guid.CreateVersion7()}";

        ErrorOr<RenameDeviceModelCommandResponse> renamed = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new RenameDeviceModelCommand(manufacturerId, modelId, new DeviceModelName(newName)));
        Assert.False(renamed.IsError, renamed.IsError ? renamed.FirstError.Description : string.Empty);

        OutboxMessage row = Assert.Single(await ReadRowsAsync("dm.device-model.renamed.v1", modelId.Value.ToString()));
        Assert.Contains(newName, row.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemoveDeviceModel_WritesARemovedRow()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ManufacturerId manufacturerId = await CreateManufacturerAsync(dispatcher);
        DeviceModelInternalId modelId = await AddDeviceModelAsync(dispatcher, manufacturerId);

        ErrorOr<RemoveDeviceModelCommandResponse> removed = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new RemoveDeviceModelCommand(manufacturerId, modelId));
        Assert.False(removed.IsError, removed.IsError ? removed.FirstError.Description : string.Empty);

        Assert.Single(await ReadRowsAsync("dm.device-model.removed.v1", modelId.Value.ToString()));
    }

    [Fact]
    public async Task DeleteManufacturer_WritesARemovedRowPerModel()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ManufacturerId manufacturerId = await CreateManufacturerAsync(dispatcher);
        DeviceModelInternalId first = await AddDeviceModelAsync(dispatcher, manufacturerId);
        DeviceModelInternalId second = await AddDeviceModelAsync(dispatcher, manufacturerId);

        ErrorOr<DeleteManufacturerCommandResponse> deleted = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new DeleteManufacturerCommand(manufacturerId));
        Assert.False(deleted.IsError, deleted.IsError ? deleted.FirstError.Description : string.Empty);

        IReadOnlyList<OutboxMessage> rows = await ReadRowsAsync("dm.device-model.removed.v1", manufacturerId.Value.ToString());
        Assert.Equal(2, rows.Count);
        Assert.Single(rows, row => row.Content.Contains(first.Value.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Single(rows, row => row.Content.Contains(second.Value.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task UpdateManufacturer_WritesAnUpdatedRow()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ManufacturerId manufacturerId = await CreateManufacturerAsync(dispatcher);
        string newName = $"manufacturer-{Guid.CreateVersion7()}";

        ErrorOr<UpdateManufacturerCommandResponse> updated = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new UpdateManufacturerCommand(manufacturerId, new ManufacturerName(newName), Address: null));
        Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);

        OutboxMessage row = Assert.Single(await ReadRowsAsync("dm.manufacturer.updated.v1", manufacturerId.Value.ToString()));
        Assert.Contains(newName, row.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddDeviceModel_Refused_WritesNoRow()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ManufacturerId manufacturerId = await CreateManufacturerAsync(dispatcher);
        string name = $"model-{Guid.CreateVersion7()}";
        await AddDeviceModelAsync(dispatcher, manufacturerId, name);

        ErrorOr<AddDeviceModelCommandResponse> again = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new AddDeviceModelCommand(manufacturerId, new DeviceModelName(name)));

        Assert.True(again.IsError);
        Assert.Single(await ReadRowsAsync("dm.device-model.added.v1", name));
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

    private static async Task<ManufacturerId> CreateManufacturerAsync(ISerginDispatcher dispatcher, string? name = null)
    {
        ErrorOr<CreateManufacturerCommandResponse> created = await dispatcher.SendAsync(
            new CreateManufacturerCommand(new ManufacturerName(name ?? $"manufacturer-{Guid.CreateVersion7()}"), Address: null));

        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
        return new ManufacturerId(created.Value.Id);
    }

    private static async Task<DeviceModelInternalId> AddDeviceModelAsync(
        ISerginDispatcher dispatcher, ManufacturerId manufacturerId, string? name = null)
    {
        ErrorOr<AddDeviceModelCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new AddDeviceModelCommand(manufacturerId, new DeviceModelName(name ?? $"model-{Guid.CreateVersion7()}")));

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
