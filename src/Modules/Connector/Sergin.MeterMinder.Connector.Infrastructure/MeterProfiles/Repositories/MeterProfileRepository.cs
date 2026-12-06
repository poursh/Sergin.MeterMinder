using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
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
}
