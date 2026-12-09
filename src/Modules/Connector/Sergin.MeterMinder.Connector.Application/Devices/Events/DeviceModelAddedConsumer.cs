using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.Connector.Application.Devices.Events;

/// <summary>
/// Copies a model DeviceManagement added, and its manufacturer's name the event carries, each when newer than its copy.
/// </summary>
internal sealed class DeviceModelAddedConsumer(
    IInbox<IConnectorUnitOfWork> inbox,
    IConnectorUnitOfWork unitOfWork,
    IDeviceRepository copy)
    : InboxIntegrationEventHandler<DeviceModelAddedIntegrationEvent, IConnectorUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceModelAddedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var writer = new DeviceCopyWriter(copy);
        var modelId = new DeviceModelReference(integrationEvent.DeviceModelId);
        var manufacturerId = new ManufacturerReference(integrationEvent.ManufacturerId);

        writer.WriteModel(
            await copy.GetModelAsync(modelId, cancellationToken),
            modelId,
            integrationEvent.Name,
            manufacturerId,
            integrationEvent.OccurredOnUtc);

        writer.WriteManufacturer(
            await copy.GetManufacturerAsync(manufacturerId, cancellationToken),
            manufacturerId,
            integrationEvent.ManufacturerName,
            integrationEvent.OccurredOnUtc);
    }
}
