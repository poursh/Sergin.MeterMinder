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
}
