using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Events;

/// <summary>
/// Opens a Pending meter profile for a device DeviceManagement created, on the connection settings that are the default for
/// the device's model, or else on the default record, with the name
/// pre-filled when the device's id is an FID2 logical device name no live profile holds. Once per delivery (the inbox); a
/// device that already has a live profile gets no second one, and a device already deleted (its delete overtook this event,
/// leaving a <see cref="RetiredDevice"/> tombstone) gets none.
/// <para>
/// With neither a record for the model nor a default record there is nothing to open the profile on: the handler logs a
/// warning and throws, so the inbox row is not saved and the relay delivers the message again later, when a default may
/// exist. Open missing profiles re-drives such a device too.
/// </para>
/// </summary>
internal sealed partial class DeviceCreatedConsumer(
    IInbox<IConnectorUnitOfWork> inbox,
    IConnectorUnitOfWork unitOfWork,
    IMeterProfileRepository profiles,
    IConnectionSettingsRepository settings,
    ILogger<DeviceCreatedConsumer> logger)
    : InboxIntegrationEventHandler<DeviceCreatedIntegrationEvent, IConnectorUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var device = new DeviceReference(integrationEvent.DeviceId);

        if (await profiles.IsRetiredAsync(device, cancellationToken)
            || await profiles.GetByDeviceAsync(device, cancellationToken) is not null)
        {
            return;
        }

        ConnectionSettings? defaults = await settings.GetForModelAsync(integrationEvent.DeviceModelId, cancellationToken)
            ?? await settings.GetDefaultAsync(cancellationToken);

        if (defaults is null)
        {
            LogNoDefaultSettings(integrationEvent.DeviceId);
            throw new InvalidOperationException(
                $"No default connection settings record exists to open device {integrationEvent.DeviceId}'s meter profile on; the delivery is retried.");
        }

        profiles.Insert(MeterProfile.Open(device, defaults.Id, await NameFromAsync(integrationEvent.DeviceIdText, cancellationToken)));
    }

    // A name another live profile holds is left out rather than refused: the profile opens Pending either way, and the
    // name can be entered once the other profile lets it go.
    private async Task<LogicalDeviceName?> NameFromAsync(string deviceIdText, CancellationToken cancellationToken)
    {
        if (!LogicalDeviceName.IsValid(deviceIdText))
        {
            return null;
        }

        var name = new LogicalDeviceName(deviceIdText);

        return await profiles.IsTakenAsync(name, cancellationToken) ? null : name;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Device {DeviceId} was created, but no default connection settings record exists: its meter profile is not opened yet, and the event is retried.")]
    private partial void LogNoDefaultSettings(Guid deviceId);
}
