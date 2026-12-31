using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Repositories;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceModelProfiles.Repositories;

internal class DeviceModelProfileRepository(IDeviceCommunicationDbContext dbContext)
    : EfRepository<DeviceModelProfile, DeviceModelProfileId>(dbContext), IDeviceModelProfileRepository
{
    public async Task<DeviceModelProfile?> GetByModelAsync(DeviceModelReference modelId, CancellationToken cancellationToken = default)
        => TrackedFor(modelId)
            ?? (await Set.Where(p => p.DeviceModelId == modelId).ToListAsync(cancellationToken)).FirstOrDefault(Live);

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

        foreach (DeviceModelProfile profile in stored.Where(Live))
        {
            found[profile.DeviceModelId] = profile;
        }

        return found;
    }

    public Task<bool> AnyUsingConnectionProfileAsync(ConnectionProfileId id, CancellationToken cancellationToken = default)
        => AnyAsync(p => p.ConnectionProfileId == id || p.FirmwareConnections.Any(c => c.ConnectionProfileId == id), cancellationToken);

    // A profile opened or changed earlier in this unit of work is not in the database yet (or not as it now is), so the
    // tracked set answers first. A profile removed in this unit of work is not live: pending, it is Deleted; saved, the
    // soft delete leaves it Unchanged with deleted_at_utc set, and Local still holds it.
    private DeviceModelProfile? TrackedFor(DeviceModelReference modelId)
        => Set.Local.FirstOrDefault(p => p.DeviceModelId == modelId && Live(p));

    private bool Live(DeviceModelProfile profile) => LiveTracked.IsLive(Set, profile);
}
