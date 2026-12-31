using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Devices.Events;

/// <summary>
/// Copies a model DeviceManagement renamed, and its manufacturer's name the event carries, each when newer than its copy.
/// </summary>
internal sealed class DeviceModelRenamedConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceRepository copy)
    : InboxIntegrationEventHandler<DeviceModelRenamedIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceModelRenamedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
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
            kind: null,
            integrationEvent.OccurredOnUtc);

        writer.WriteManufacturer(
            await copy.GetManufacturerAsync(manufacturerId, cancellationToken),
            manufacturerId,
            integrationEvent.ManufacturerName,
            integrationEvent.OccurredOnUtc);
    }
}
