using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Devices.Events;

/// <summary>
/// Copies a firmware version DeviceManagement added, when the event is newer than the copy. A version already removed (its
/// tombstone) takes nothing, so a late add does not bring it back.
/// </summary>
internal sealed class FirmwareVersionAddedConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceRepository copy)
    : InboxIntegrationEventHandler<FirmwareVersionAddedIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(FirmwareVersionAddedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var id = new FirmwareVersionReference(integrationEvent.FirmwareVersionId);

        new DeviceCopyWriter(copy).WriteFirmware(
            await copy.GetFirmwareAsync(id, cancellationToken),
            id,
            new DeviceModelReference(integrationEvent.DeviceModelId),
            integrationEvent.Version,
            integrationEvent.OccurredOnUtc);
    }
}
