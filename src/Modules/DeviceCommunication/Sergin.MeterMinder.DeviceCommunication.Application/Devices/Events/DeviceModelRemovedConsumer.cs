using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Devices.Events;

/// <summary>
/// Marks a model DeviceManagement removed, whatever the order: a remove that overtook its add leaves a tombstone named from
/// this event, and the late add then changes nothing. The model's profile is retired with it, and the device profiles still
/// on the model are re-assessed in the same save with no model profile: the Generic standard and no defaults to inherit.
/// </summary>
internal sealed class DeviceModelRemovedConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceRepository copy,
    IDeviceModelProfileRepository modelProfiles,
    IDeviceProfileRepository profiles,
    DeviceProfileReassessor reassessor)
    : InboxIntegrationEventHandler<DeviceModelRemovedIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceModelRemovedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var modelId = new DeviceModelReference(integrationEvent.DeviceModelId);

        new DeviceCopyWriter(copy).WriteRemovedModel(
            await copy.GetModelAsync(modelId, cancellationToken),
            modelId,
            integrationEvent.Name,
            new ManufacturerReference(integrationEvent.ManufacturerId),
            integrationEvent.OccurredOnUtc);

        DeviceModelProfile? retired = await modelProfiles.GetByModelAsync(modelId, cancellationToken);

        if (retired is not null)
        {
            modelProfiles.Remove(retired);
        }

        // A device that inherited a default key loses it: its effective key changed, so the counter rule applies too.
        bool encryptionChanged = retired?.DefaultKey(DeviceKeyKind.Encryption) is not null;
        bool authenticationChanged = retired?.DefaultKey(DeviceKeyKind.Authentication) is not null;

        List<DeviceProfileToJudge> batch =
            [.. (await profiles.GetByModelAsync(modelId, cancellationToken)).Select(deviceProfile => new DeviceProfileToJudge(deviceProfile, Model: null))];

        foreach (DeviceProfileToJudge item in batch)
        {
            item.Profile.ForgetPushCounterIfInheriting(encryptionChanged, authenticationChanged);
        }

        await reassessor.ReassessAllAsync(batch, cancellationToken);
    }
}
