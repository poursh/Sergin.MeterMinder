using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.Connector.Application.Devices.Events;

/// <summary>
/// Copies a firmware version DeviceManagement changed, when the event is newer than the copy. An update that overtook the
/// add creates the copy; a removed version takes nothing.
/// </summary>
internal sealed class FirmwareVersionUpdatedConsumer(
    IInbox<IConnectorUnitOfWork> inbox,
    IConnectorUnitOfWork unitOfWork,
    IDeviceRepository copy)
    : InboxIntegrationEventHandler<FirmwareVersionUpdatedIntegrationEvent, IConnectorUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(FirmwareVersionUpdatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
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
