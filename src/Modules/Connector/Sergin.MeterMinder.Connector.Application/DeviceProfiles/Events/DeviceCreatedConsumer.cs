using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.Connector.Application.Devices;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Events;

/// <summary>
/// Copies a device DeviceManagement created into the Connector's copy of DM's names, and opens a Pending device profile
/// for it on the connection profile that is the default for the device's model, or else on the default record, with the name
/// pre-filled when the device's id is an FID2 logical device name no live profile holds. Once per delivery (the inbox); a
/// device that already has a live profile gets no second one, and a device already deleted (its delete overtook this event,
/// leaving a <see cref="RetiredDevice"/> tombstone) gets none.
/// <para>
/// With neither a record for the model nor a default record there is nothing to open the profile on: the handler logs a
/// warning and throws, so the inbox row is not saved and the relay delivers the message again later, when a default may
/// exist. Sync from Device Management re-drives such a device too.
/// </para>
/// </summary>
internal sealed partial class DeviceCreatedConsumer(
    IInbox<IConnectorUnitOfWork> inbox,
    IConnectorUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles,
    IConnectionProfileRepository settings,
    IDeviceRepository copy,
    ILogger<DeviceCreatedConsumer> logger)
    : InboxIntegrationEventHandler<DeviceCreatedIntegrationEvent, IConnectorUnitOfWork>(inbox, unitOfWork)
{
    public override async Task Handle(DeviceCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var device = new DeviceReference(integrationEvent.DeviceId);

        if (await profiles.IsRetiredAsync(device, cancellationToken))
        {
            return;
        }

        // The copy rides this save: when no default connection profile exists below, the throw rolls it back too, and the
        // retried delivery writes it with the profile.
        new DeviceCopyWriter(copy).WriteDevice(
            await copy.GetDeviceAsync(device, cancellationToken),
            device,
            integrationEvent.DeviceIdText,
            new DeviceModelReference(integrationEvent.DeviceModelId),
            integrationEvent.OccurredOnUtc);

        if (await profiles.GetByDeviceAsync(device, cancellationToken) is not null)
        {
            return;
        }

        ConnectionProfile? defaults = await settings.GetForModelAsync(integrationEvent.DeviceModelId, cancellationToken)
            ?? await settings.GetDefaultAsync(cancellationToken);

        if (defaults is null)
        {
            LogNoDefaultSettings(integrationEvent.DeviceId);
            throw new InvalidOperationException(
                $"No default connection profile exists to open device {integrationEvent.DeviceId}'s device profile on; the delivery is retried.");
        }

        profiles.Insert(DeviceProfile.Open(device, defaults.Id, await NameFromAsync(integrationEvent.DeviceIdText, cancellationToken)));
    }

    // A name another live profile holds is left out rather than refused: the profile opens Pending either way, and the
    // name can be entered once the other profile lets it go.
    private async Task<LogicalDeviceName?> NameFromAsync(string deviceIdText, CancellationToken cancellationToken)
    {
        if (!Fid2Standard.IsFid2Name(deviceIdText))
        {
            return null;
        }

        var name = new LogicalDeviceName(deviceIdText);

        return await profiles.IsTakenAsync(name, cancellationToken) ? null : name;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Device {DeviceId} was created, but no default connection profile exists: its device profile is not opened yet, and the event is retried.")]
    private partial void LogNoDefaultSettings(Guid deviceId);
}
