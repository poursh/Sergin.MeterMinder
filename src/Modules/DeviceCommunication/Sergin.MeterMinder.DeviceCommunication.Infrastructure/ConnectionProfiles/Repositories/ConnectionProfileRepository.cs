using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Repositories;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.ConnectionProfiles.Repositories;

internal class ConnectionProfileRepository(IDeviceCommunicationDbContext dbContext)
    : EfRepository<ConnectionProfile, ConnectionProfileId>(dbContext), IConnectionProfileRepository
{
    public Task<ConnectionProfile?> GetDefaultAsync(CancellationToken cancellationToken = default)
        => Set.SingleOrDefaultAsync(s => s.IsDefault, cancellationToken);

    public Task<bool> IsTakenAsync(ConnectionProfileName key, CancellationToken cancellationToken = default)
        => AnyAsync(s => s.Name == key, cancellationToken);

    public Task<bool> IsTakenByOtherAsync(ConnectionProfileName key, ConnectionProfileId exceptId, CancellationToken cancellationToken = default)
        => AnyAsync(s => s.Name == key && s.Id != exceptId, cancellationToken);
}
