using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Domain.Repositories;

namespace Sergin.MeterMinder.Connector.Domain.MeterProfiles;

public interface IMeterProfileRepository : IRepository<MeterProfile, MeterProfileId>, IUniqueKeyRepository<LogicalDeviceName>
{
    /// <summary>The live profile of a device, if one is open; <c>ix_meter_profile_device_id</c> allows at most one.</summary>
    Task<MeterProfile?> GetByDeviceAsync(DeviceReference deviceId, CancellationToken cancellationToken = default);

    /// <summary>Whether a live profile uses the settings record: one that does cannot be deleted.</summary>
    Task<bool> AnyUsingSettingsAsync(ConnectionSettingsId settingsId, CancellationToken cancellationToken = default);
}
