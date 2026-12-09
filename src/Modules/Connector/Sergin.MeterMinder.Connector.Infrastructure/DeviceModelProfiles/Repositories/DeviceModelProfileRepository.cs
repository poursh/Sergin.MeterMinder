using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Repositories;

namespace Sergin.MeterMinder.Connector.Infrastructure.DeviceModelProfiles.Repositories;

internal class DeviceModelProfileRepository(IConnectorDbContext dbContext)
    : EfRepository<DeviceModelProfile, DeviceModelProfileId>(dbContext), IDeviceModelProfileRepository
{
    public async Task<DeviceModelProfile?> GetByModelAsync(DeviceModelReference modelId, CancellationToken cancellationToken = default)
        => TrackedFor(modelId) ?? await Set.SingleOrDefaultAsync(p => p.DeviceModelId == modelId, cancellationToken);

    public async Task<IReadOnlyDictionary<DeviceModelReference, DeviceModelProfile>> GetByModelsAsync(
        IReadOnlyCollection<DeviceModelReference> modelIds, CancellationToken cancellationToken = default)
    {
        Dictionary<DeviceModelReference, DeviceModelProfile> found = [];

        foreach (DeviceModelReference id in modelIds)
        {
            if (TrackedFor(id) is { } pending)
            {
                found[id] = pending;
            }
        }

        List<DeviceModelReference> missing = [.. modelIds.Where(id => !found.ContainsKey(id))];
        List<DeviceModelProfile> stored = await Set.Where(p => missing.Contains(p.DeviceModelId)).ToListAsync(cancellationToken);

        foreach (DeviceModelProfile profile in stored)
        {
            found[profile.DeviceModelId] = profile;
        }

        return found;
    }

    public Task<bool> AnyUsingConnectionProfileAsync(ConnectionProfileId id, CancellationToken cancellationToken = default)
        => AnyAsync(p => p.ConnectionProfileId == id, cancellationToken);

    // A profile opened or changed earlier in this unit of work is not in the database yet (or not as it now is), so the
    // tracked set answers first. Local holds the Added, Modified and Unchanged entities and never a Deleted one, so a profile
    // removed in this unit of work is not found.
    private DeviceModelProfile? TrackedFor(DeviceModelReference modelId)
        => Set.Local.FirstOrDefault(p => p.DeviceModelId == modelId);
}
