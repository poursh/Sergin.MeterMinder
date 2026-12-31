using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Devices.Events;

/// <summary>
/// Copies a model DeviceManagement added, and its manufacturer's name the event carries, each when newer than its copy, and
/// opens the model's profile (Generic, nothing else) unless it has a live one or the model was removed already.
/// </summary>
internal sealed class DeviceModelAddedConsumer(
    IInbox<IDeviceCommunicationUnitOfWork> inbox,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceRepository copy,
    IDeviceModelProfileRepository modelProfiles)
    : InboxIntegrationEventHandler<DeviceModelAddedIntegrationEvent, IDeviceCommunicationUnitOfWork>(inbox, unitOfWork)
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
            DeviceKindNames.Parse(integrationEvent.Kind),
            integrationEvent.OccurredOnUtc);

        writer.WriteManufacturer(
            await copy.GetManufacturerAsync(manufacturerId, cancellationToken),
            manufacturerId,
            integrationEvent.ManufacturerName,
            integrationEvent.OccurredOnUtc);

        // The row now holds the model's removal if there is one (a tombstone an earlier remove left), found tracked either way.
        DeviceModel? model = await copy.GetModelAsync(modelId, cancellationToken);

        if (model is { RemovedAtUtc: null } && await modelProfiles.GetByModelAsync(modelId, cancellationToken) is null)
        {
            modelProfiles.Insert(DeviceModelProfile.Open(modelId));
        }
    }
}
