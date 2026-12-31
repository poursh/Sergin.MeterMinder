using Sergin.MeterMinder.DeviceCommunication.Application.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Events;

/// <summary>
/// Copies a device DeviceManagement created into Device Communication's copy of DM's names, and opens a device profile for it on its
/// model, with no connection profile and no keys of its own (it inherits its model's), and the name pre-filled when the
/// model's standard reads one from the device's id and no live profile holds it. Readiness, run in
/// the same save, settles its status. Once per delivery (the inbox); a device that already has a live profile gets no second
/// one (it takes the expected firmware when newer), and a device already deleted (its delete overtook this event, leaving a <see cref="RetiredDevice"/> tombstone) gets none.
/// </summary>
internal sealed class DeviceCreatedConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles,
    IDeviceModelProfileRepository modelProfiles,
    IDeviceRepository copy,
    DeviceStandardRegistry standards)
    : InboxIntegrationEventHandler<DeviceCreatedIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var device = new DeviceReference(integrationEvent.DeviceId);

        if (await profiles.IsRetiredAsync(device, cancellationToken))
        {
            return;
        }

        var modelId = new DeviceModelReference(integrationEvent.DeviceModelId);

        new DeviceCopyWriter(copy).WriteDevice(
            await copy.GetDeviceAsync(device, cancellationToken),
            device,
            integrationEvent.DeviceIdText,
            modelId,
            integrationEvent.OccurredOnUtc);

        FirmwareVersionReference? expected = integrationEvent.ExpectedFirmwareId is { } expectedId ? new FirmwareVersionReference(expectedId) : null;

        if (await profiles.GetByDeviceAsync(device, cancellationToken) is { } existing)
        {
            // A create delivered after later events changes only what is newer.
            existing.ApplyExpectedFirmware(expected, integrationEvent.OccurredOnUtc);
            return;
        }

        DeviceModelProfile? model = await modelProfiles.GetByModelAsync(modelId, cancellationToken);

        profiles.Insert(DeviceProfile.Open(
            device, modelId, await NameFromAsync(model, integrationEvent.DeviceIdText, cancellationToken), expected, integrationEvent.OccurredOnUtc));
    }

    // A name another live profile holds is left out rather than refused: the profile opens Pending either way, and the
    // name can be entered once the other profile lets it go.
    private async Task<LogicalDeviceName?> NameFromAsync(DeviceModelProfile? model, string deviceIdText, CancellationToken cancellationToken)
    {
        LogicalDeviceName? name = standards.GetOrGeneric(model?.Standard).NameFromDeviceId(deviceIdText);

        return name is not null && !await profiles.IsTakenAsync(name, cancellationToken) ? name : null;
    }
}
