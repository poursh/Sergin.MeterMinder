using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Repositories;

namespace Sergin.MeterMinder.Connector.Infrastructure.ConnectionSettingsAggregate.Repositories;

internal class ConnectionSettingsRepository(IConnectorDbContext dbContext)
    : EfRepository<ConnectionSettings, ConnectionSettingsId>(dbContext), IConnectionSettingsRepository
{
    public Task<ConnectionSettings?> GetDefaultAsync(CancellationToken cancellationToken = default)
        => Set.SingleOrDefaultAsync(s => s.IsDefault, cancellationToken);

    public Task<ConnectionSettings?> GetForModelAsync(Guid deviceModelId, CancellationToken cancellationToken = default)
        => Set.SingleOrDefaultAsync(s => s.DeviceModelIds.Any(m => m.Value == deviceModelId), cancellationToken);

    public Task<bool> IsTakenAsync(ConnectionSettingsName key, CancellationToken cancellationToken = default)
        => AnyAsync(s => s.Name == key, cancellationToken);

    public Task<bool> IsTakenByOtherAsync(ConnectionSettingsName key, ConnectionSettingsId exceptId, CancellationToken cancellationToken = default)
        => AnyAsync(s => s.Name == key && s.Id != exceptId, cancellationToken);
}
