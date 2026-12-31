using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Devices.Events;

/// <summary>Copies a manufacturer's new name when newer than the copy, recording a manufacturer the copy has not seen yet.</summary>
internal sealed class ManufacturerUpdatedConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceRepository copy)
    : InboxIntegrationEventHandler<ManufacturerUpdatedIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(ManufacturerUpdatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var manufacturerId = new ManufacturerReference(integrationEvent.ManufacturerId);

        new DeviceCopyWriter(copy).WriteManufacturer(
            await copy.GetManufacturerAsync(manufacturerId, cancellationToken),
            manufacturerId,
            integrationEvent.Name,
            integrationEvent.OccurredOnUtc);
    }
}
