using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Repositories;

namespace Sergin.MeterMinder.Connector.Infrastructure.ConnectionProfiles.Repositories;

internal class ConnectionProfileRepository(IConnectorDbContext dbContext)
    : EfRepository<ConnectionProfile, ConnectionProfileId>(dbContext), IConnectionProfileRepository
{
    public Task<ConnectionProfile?> GetDefaultAsync(CancellationToken cancellationToken = default)
        => Set.SingleOrDefaultAsync(s => s.IsDefault, cancellationToken);

    public Task<ConnectionProfile?> GetForModelAsync(Guid deviceModelId, CancellationToken cancellationToken = default)
        => Set.SingleOrDefaultAsync(s => s.DeviceModelIds.Any(m => m.Value == deviceModelId), cancellationToken);

    public Task<bool> IsTakenAsync(ConnectionProfileName key, CancellationToken cancellationToken = default)
        => AnyAsync(s => s.Name == key, cancellationToken);

    public Task<bool> IsTakenByOtherAsync(ConnectionProfileName key, ConnectionProfileId exceptId, CancellationToken cancellationToken = default)
        => AnyAsync(s => s.Name == key && s.Id != exceptId, cancellationToken);
}
