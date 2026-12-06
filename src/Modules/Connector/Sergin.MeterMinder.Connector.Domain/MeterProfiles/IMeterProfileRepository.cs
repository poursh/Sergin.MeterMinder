using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Domain.Repositories;

namespace Sergin.MeterMinder.Connector.Domain.MeterProfiles;

public interface IMeterProfileRepository : IRepository<MeterProfile, MeterProfileId>, IUniqueKeyRepository<LogicalDeviceName>
{
    /// <summary>The live profile of a device, if one is open; <c>ix_meter_profile_device_id</c> allows at most one.</summary>
    Task<MeterProfile?> GetByDeviceAsync(DeviceReference deviceId, CancellationToken cancellationToken = default);

    /// <summary>Whether a live profile uses the settings record: one that does cannot be deleted.</summary>
    Task<bool> AnyUsingSettingsAsync(ConnectionSettingsId settingsId, CancellationToken cancellationToken = default);

    /// <summary>Whether DeviceManagement deleted the device (a <see cref="RetiredDevice"/> tombstone exists).</summary>
    Task<bool> IsRetiredAsync(DeviceReference deviceId, CancellationToken cancellationToken = default);

    /// <summary>Adds the device's tombstone unless it has one; saved with the caller's unit of work.</summary>
    Task MarkRetiredAsync(DeviceReference deviceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Those of <paramref name="deviceIds"/> that must get no new profile: a profile live or retired (a retired profile is a
    /// retired device, never reopened), or a <see cref="RetiredDevice"/> tombstone.
    /// </summary>
    Task<IReadOnlySet<DeviceReference>> WithProfileOrRetiredAsync(
        IReadOnlyCollection<DeviceReference> deviceIds, CancellationToken cancellationToken = default);

    /// <summary>Whether a live profile other than <paramref name="exceptId"/> uses the name — <c>IsTakenAsync</c> for an update.</summary>
    Task<bool> IsTakenByOtherAsync(LogicalDeviceName key, MeterProfileId exceptId, CancellationToken cancellationToken = default);
}
