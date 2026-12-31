using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.Events;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Infrastructure.Events.Integration;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using DcDevice = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.Device;
using DcDeviceModel = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.DeviceModel;
using DcManufacturer = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.Manufacturer;
using ManufacturerReference = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.ManufacturerReference;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// Device Communication's copy of DeviceManagement's names follows DM's events: newest source time wins, a removed model keeps a
/// tombstone, a deleted device drops its row, and the manufacturer's name is its own row. Envelopes by hand, for ids dm never
/// saw, so the order is the test's.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceManagementCopyTests(SerginWebApiFactory<Program> factory)
{
    private static readonly DateTime t0 = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task DeviceCreated_CopiesTheDevice()
    {
        await EnsureDefaultConnectionProfileAsync();
        var deviceId = Guid.CreateVersion7();
        var modelId = Guid.CreateVersion7();

        await DeliverAsync("dm.device.created.v1", new DeviceCreatedIntegrationEvent(Guid.CreateVersion7(), t0, deviceId, "created-text", modelId));

        DcDevice? copy = await ReadDeviceAsync(deviceId);
        Assert.NotNull(copy);
        Assert.Equal("created-text", copy.DeviceIdText);
        Assert.Equal(modelId, copy.DeviceModelId.Value);
    }

    [Fact]
    public async Task DeviceUpdated_Newer_ReplacesTheCopy()
    {
        var deviceId = Guid.CreateVersion7();
        var modelId = Guid.CreateVersion7();
        await DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(Guid.CreateVersion7(), t0, deviceId, "first", modelId));

        await DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(Guid.CreateVersion7(), t0.AddSeconds(1), deviceId, "second", modelId));

        Assert.Equal("second", (await ReadDeviceAsync(deviceId))?.DeviceIdText);
    }

    [Fact]
    public async Task DeviceUpdated_Older_IsDropped()
    {
        var deviceId = Guid.CreateVersion7();
        var modelId = Guid.CreateVersion7();
        await DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(Guid.CreateVersion7(), t0.AddSeconds(1), deviceId, "newer", modelId));

        await DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(Guid.CreateVersion7(), t0, deviceId, "older", modelId));

        Assert.Equal("newer", (await ReadDeviceAsync(deviceId))?.DeviceIdText);
    }

    [Fact]
    public async Task DeviceDeleted_DropsTheCopy_AndALaterUpdateIsDropped()
    {
        var deviceId = Guid.CreateVersion7();
        var modelId = Guid.CreateVersion7();
        await DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(Guid.CreateVersion7(), t0, deviceId, "live", modelId));

        await DeliverAsync("dm.device.deleted.v1", new DeviceDeletedIntegrationEvent(Guid.CreateVersion7(), t0.AddSeconds(1), deviceId));
        Assert.Null(await ReadDeviceAsync(deviceId));

        await DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(Guid.CreateVersion7(), t0.AddSeconds(2), deviceId, "late", modelId));
        Assert.Null(await ReadDeviceAsync(deviceId));
    }

    [Fact]
    public async Task ModelAdded_CopiesTheModelAndItsManufacturer()
    {
        var modelId = Guid.CreateVersion7();
        var manufacturerId = Guid.CreateVersion7();

        await DeliverAsync("dm.device-model.added.v1", new DeviceModelAddedIntegrationEvent(
            Guid.CreateVersion7(), t0, modelId, manufacturerId, "model", "maker"));

        DcDeviceModel? model = await ReadModelAsync(modelId);
        Assert.NotNull(model);
        Assert.Equal("model", model.Name);
        Assert.Equal(manufacturerId, model.ManufacturerId.Value);
        Assert.Null(model.RemovedAtUtc);
        Assert.Equal("maker", (await ReadManufacturerAsync(manufacturerId))?.Name);
    }

    [Fact]
    public async Task ModelRenamed_Older_IsDropped()
    {
        var modelId = Guid.CreateVersion7();
        var manufacturerId = Guid.CreateVersion7();
        await DeliverAsync("dm.device-model.renamed.v1", new DeviceModelRenamedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), modelId, manufacturerId, "newer", "maker"));

        await DeliverAsync("dm.device-model.added.v1", new DeviceModelAddedIntegrationEvent(
            Guid.CreateVersion7(), t0, modelId, manufacturerId, "older", "maker"));

        Assert.Equal("newer", (await ReadModelAsync(modelId))?.Name);
    }

    [Fact]
    public async Task ModelRemoved_BeforeAdded_LeavesTheTombstone()
    {
        var modelId = Guid.CreateVersion7();
        var manufacturerId = Guid.CreateVersion7();
        await DeliverAsync("dm.device-model.removed.v1", new DeviceModelRemovedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), modelId, manufacturerId, "removed-name"));

        await DeliverAsync("dm.device-model.added.v1", new DeviceModelAddedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(2), modelId, manufacturerId, "added-name", "maker"));

        DcDeviceModel? model = await ReadModelAsync(modelId);
        Assert.NotNull(model);
        Assert.NotNull(model.RemovedAtUtc);
        Assert.Equal("removed-name", model.Name);
    }

    [Fact]
    public async Task ManufacturerUpdated_RenamesTheManufacturer()
    {
        var modelId = Guid.CreateVersion7();
        var manufacturerId = Guid.CreateVersion7();
        await DeliverAsync("dm.device-model.added.v1", new DeviceModelAddedIntegrationEvent(
            Guid.CreateVersion7(), t0, modelId, manufacturerId, "model", "old maker"));

        await DeliverAsync("dm.manufacturer.updated.v1", new ManufacturerUpdatedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), manufacturerId, "new maker"));

        Assert.Equal("new maker", (await ReadManufacturerAsync(manufacturerId))?.Name);
    }

    [Fact]
    public async Task ManufacturerUpdated_Older_IsDropped()
    {
        var manufacturerId = Guid.CreateVersion7();
        await DeliverAsync("dm.manufacturer.updated.v1", new ManufacturerUpdatedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), manufacturerId, "newer"));

        await DeliverAsync("dm.manufacturer.updated.v1", new ManufacturerUpdatedIntegrationEvent(
            Guid.CreateVersion7(), t0, manufacturerId, "older"));

        Assert.Equal("newer", (await ReadManufacturerAsync(manufacturerId))?.Name);
    }

    [Fact]
    public async Task ManufacturerUpdated_ThenAnOlderModelAdded_KeepsTheNewerManufacturerName()
    {
        var modelId = Guid.CreateVersion7();
        var manufacturerId = Guid.CreateVersion7();
        await DeliverAsync("dm.manufacturer.updated.v1", new ManufacturerUpdatedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(2), manufacturerId, "renamed maker"));

        await DeliverAsync("dm.device-model.added.v1", new DeviceModelAddedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), modelId, manufacturerId, "model", "original maker"));

        Assert.Equal("renamed maker", (await ReadManufacturerAsync(manufacturerId))?.Name);
        Assert.Equal("model", (await ReadModelAsync(modelId))?.Name);
    }

    [Fact]
    public async Task ManufacturerUpdated_ForAnUnknownManufacturer_RecordsIt()
    {
        var manufacturerId = Guid.CreateVersion7();

        await DeliverAsync("dm.manufacturer.updated.v1", new ManufacturerUpdatedIntegrationEvent(
            Guid.CreateVersion7(), t0, manufacturerId, "first seen"));

        Assert.Equal("first seen", (await ReadManufacturerAsync(manufacturerId))?.Name);
    }

    [Fact]
    public async Task SameMessageDeliveredTwice_AppliesOnce()
    {
        var deviceId = Guid.CreateVersion7();
        var modelId = Guid.CreateVersion7();
        IntegrationEventEnvelope first = Envelope("dm.device.updated.v1",
            new DeviceUpdatedIntegrationEvent(Guid.CreateVersion7(), t0, deviceId, "first", modelId));
        InProcessIntegrationEventDispatcher transport = factory.Services.GetRequiredService<InProcessIntegrationEventDispatcher>();

        await transport.DispatchAsync(first, CancellationToken.None);
        await transport.DispatchAsync(first, CancellationToken.None);
        await DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(Guid.CreateVersion7(), t0.AddSeconds(-1), deviceId, "older", modelId));

        DcDevice? copy = await ReadDeviceAsync(deviceId);
        Assert.Equal("first", copy?.DeviceIdText);
        Assert.Equal(t0, copy?.SourceOccurredAtUtc);
    }

    internal async Task DeliverAsync(string type, IIntegrationEvent integrationEvent)
    {
        InProcessIntegrationEventDispatcher transport = factory.Services.GetRequiredService<InProcessIntegrationEventDispatcher>();
        await transport.DispatchAsync(Envelope(type, integrationEvent), CancellationToken.None);
    }

    private IntegrationEventEnvelope Envelope(string type, IIntegrationEvent integrationEvent)
    {
        IIntegrationEventSerializer serializer = factory.Services.GetRequiredService<IIntegrationEventSerializer>();
        return new(Guid.CreateVersion7(), type, serializer.Serialize(integrationEvent), integrationEvent.OccurredOnUtc, $"test-{Guid.CreateVersion7()}", null);
    }

    private async Task EnsureDefaultConnectionProfileAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<CreateConnectionProfileCommandResponse> created = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
            new ConnectionProfileName($"profile-{Guid.CreateVersion7()}"), new ClientSap(1), new ClientSystemTitle("SRG00001"),
            new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), IsDefault: true));

        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
    }

    internal async Task<DcDevice?> ReadDeviceAsync(Guid deviceId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceCommunicationDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>();
        return await context.Set<DcDevice>().AsNoTracking().SingleOrDefaultAsync(d => d.DeviceId == new DeviceReference(deviceId));
    }

    internal async Task<DcDeviceModel?> ReadModelAsync(Guid modelId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceCommunicationDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>();
        return await context.Set<DcDeviceModel>().AsNoTracking().SingleOrDefaultAsync(m => m.DeviceModelId == new DeviceModelReference(modelId));
    }

    internal async Task<DcManufacturer?> ReadManufacturerAsync(Guid manufacturerId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceCommunicationDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>();
        return await context.Set<DcManufacturer>().AsNoTracking().SingleOrDefaultAsync(m => m.ManufacturerId == new ManufacturerReference(manufacturerId));
    }
}
