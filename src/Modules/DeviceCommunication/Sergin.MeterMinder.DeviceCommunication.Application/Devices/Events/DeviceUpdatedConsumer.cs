using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Devices.Events;

/// <summary>
/// Copies a device DeviceManagement changed, when the change is newer than the copy, and when it moved the device to another
/// model re-points the device's live profile in the same save (the counter rule follows the defaults it inherits, and
/// readiness judges it by the new model's standard). A device already deleted (its <see cref="RetiredDevice"/> tombstone)
/// takes no late update.
/// </summary>
internal sealed class DeviceUpdatedConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles,
    IDeviceModelProfileRepository modelProfiles,
    IDeviceRepository copy)
    : InboxIntegrationEventHandler<DeviceUpdatedIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceUpdatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var device = new DeviceReference(integrationEvent.DeviceId);

        if (await profiles.IsRetiredAsync(device, cancellationToken))
        {
            return;
        }

        var modelId = new DeviceModelReference(integrationEvent.DeviceModelId);

        bool written = new DeviceCopyWriter(copy).WriteDevice(
            await copy.GetDeviceAsync(device, cancellationToken),
            device,
            integrationEvent.DeviceIdText,
            modelId,
            integrationEvent.OccurredOnUtc);

        if (await profiles.GetByDeviceAsync(device, cancellationToken) is not { } profile)
        {
            return;
        }

        // The expected firmware has its own clock (the expected-firmware-set event writes it too), so an update older than
        // the copy of the names can still be newer than the firmware.
        profile.ApplyExpectedFirmware(
            integrationEvent.ExpectedFirmwareId is { } expectedId ? new FirmwareVersionReference(expectedId) : null,
            integrationEvent.OccurredOnUtc);

        // An older event wrote nothing, and so moves nothing.
        if (!written || profile.DeviceModelId == modelId)
        {
            return;
        }

        DeviceModelProfile? from = profile.DeviceModelId is { } previous ? await modelProfiles.GetByModelAsync(previous, cancellationToken) : null;

        profile.MoveToModel(modelId, from, await modelProfiles.GetByModelAsync(modelId, cancellationToken));
    }
}
