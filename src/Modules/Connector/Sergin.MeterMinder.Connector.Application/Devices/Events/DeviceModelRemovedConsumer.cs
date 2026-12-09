using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.Connector.Application.Devices.Events;

/// <summary>
/// Marks a model DeviceManagement removed, whatever the order: a remove that overtook its add leaves a tombstone named from
/// this event, and the late add then changes nothing. The model's profile is retired with it.
/// </summary>
internal sealed class DeviceModelRemovedConsumer(
    IInbox<IConnectorUnitOfWork> inbox,
    IConnectorUnitOfWork unitOfWork,
    IDeviceRepository copy,
    IDeviceModelProfileRepository modelProfiles)
    : InboxIntegrationEventHandler<DeviceModelRemovedIntegrationEvent, IConnectorUnitOfWork>(inbox, unitOfWork)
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

        if (await modelProfiles.GetByModelAsync(modelId, cancellationToken) is { } profile)
        {
            modelProfiles.Remove(profile);
        }
    }
}
