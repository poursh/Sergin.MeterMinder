using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Repositories;

namespace Sergin.MeterMinder.Connector.Infrastructure.MeterProfiles.Repositories;

internal class MeterProfileRepository(IConnectorDbContext dbContext)
    : EfRepository<MeterProfile, MeterProfileId>(dbContext), IMeterProfileRepository
{
    public Task<MeterProfile?> GetByDeviceAsync(DeviceReference deviceId, CancellationToken cancellationToken = default)
        => Set.SingleOrDefaultAsync(p => p.DeviceId == deviceId, cancellationToken);

    public Task<bool> AnyUsingSettingsAsync(ConnectionSettingsId settingsId, CancellationToken cancellationToken = default)
        => AnyAsync(p => p.ConnectionSettingsId == settingsId, cancellationToken);

    public Task<bool> IsTakenAsync(LogicalDeviceName key, CancellationToken cancellationToken = default)
        => AnyAsync(p => p.LogicalDeviceName == key, cancellationToken);

    public Task<bool> IsRetiredAsync(DeviceReference deviceId, CancellationToken cancellationToken = default)
        => SetOf<RetiredDevice>().AnyAsync(d => d.DeviceId == deviceId, cancellationToken);

    public async Task MarkRetiredAsync(DeviceReference deviceId, CancellationToken cancellationToken = default)
    {
        DbSet<RetiredDevice> retired = SetOf<RetiredDevice>();

        if (retired.Local.Any(d => d.DeviceId == deviceId) || await retired.AnyAsync(d => d.DeviceId == deviceId, cancellationToken))
        {
            return;
        }

        retired.Add(RetiredDevice.Of(deviceId));
    }

    public Task<bool> IsTakenByOtherAsync(LogicalDeviceName key, MeterProfileId exceptId, CancellationToken cancellationToken = default)
        => AnyAsync(p => p.LogicalDeviceName == key && p.Id != exceptId, cancellationToken);

    public async Task<IReadOnlySet<DeviceReference>> WithProfileOrRetiredAsync(
        IReadOnlyCollection<DeviceReference> deviceIds, CancellationToken cancellationToken = default)
    {
        List<DeviceReference> profiled = await Set.IgnoreQueryFilters([SoftDeleteColumns.QueryFilterName])
            .Where(p => deviceIds.Contains(p.DeviceId))
            .Select(p => p.DeviceId)
            .ToListAsync(cancellationToken);

        List<DeviceReference> tombstoned = await SetOf<RetiredDevice>()
            .Where(d => deviceIds.Contains(d.DeviceId))
            .Select(d => d.DeviceId)
            .ToListAsync(cancellationToken);

        return new HashSet<DeviceReference>([.. profiled, .. tombstoned]);
    }
}
