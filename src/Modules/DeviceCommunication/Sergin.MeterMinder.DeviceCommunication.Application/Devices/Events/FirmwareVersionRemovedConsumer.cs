using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Devices.Events;

/// <summary>
/// Marks a firmware version DeviceManagement removed, whatever the order: a remove that overtook its add leaves a tombstone,
/// and the late add then changes nothing. The model profile's connection profile for the version is dropped in the same save
/// (the change raises <c>DeviceModelProfileChanged</c>); devices that still expect the version fall through to the model.
/// </summary>
internal sealed class FirmwareVersionRemovedConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceRepository copy,
    IDeviceModelProfileRepository modelProfiles)
    : InboxIntegrationEventHandler<FirmwareVersionRemovedIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(FirmwareVersionRemovedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var id = new FirmwareVersionReference(integrationEvent.FirmwareVersionId);
        var modelId = new DeviceModelReference(integrationEvent.DeviceModelId);

        new DeviceCopyWriter(copy).WriteRemovedFirmware(
            await copy.GetFirmwareAsync(id, cancellationToken), id, modelId, integrationEvent.OccurredOnUtc);

        // A model removed first has no live profile any more; nothing is left to drop.
        if (await modelProfiles.GetByModelAsync(modelId, cancellationToken) is { } profile)
        {
            profile.ClearFirmwareConnection(id);
        }
    }
}
