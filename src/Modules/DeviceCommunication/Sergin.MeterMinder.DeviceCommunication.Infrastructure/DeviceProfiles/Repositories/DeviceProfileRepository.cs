using System.Linq.Expressions;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Repositories;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceProfiles.Repositories;

internal partial class DeviceProfileRepository(IDeviceCommunicationDbContext dbContext, ILogger<DeviceProfileRepository> logger)
    : EfRepository<DeviceProfile, DeviceProfileId>(dbContext), IDeviceProfileRepository
{
    public Task<DeviceProfile?> GetByDeviceAsync(DeviceReference deviceId, CancellationToken cancellationToken = default)
        => Set.SingleOrDefaultAsync(p => p.DeviceId == deviceId, cancellationToken);

    public Task<bool> AnyUsingSettingsAsync(ConnectionProfileId settingsId, CancellationToken cancellationToken = default)
        => AnyAsync(p => p.ConnectionProfileId == settingsId, cancellationToken);

    // The soft-delete filter applies to the model profiles in the subquery too, so a retired one names nothing. A device
    // whose model names a connection profile for its expected firmware (the version's copy live) is not inheriting either:
    // the same order as DeviceProfile.ResolveConnection.
    public Task<bool> AnyInheritingTheDefaultConnectionProfileAsync(CancellationToken cancellationToken = default)
    {
        IQueryable<DeviceModelProfile> models = SetOf<DeviceModelProfile>();
        IQueryable<FirmwareVersion> liveFirmware = SetOf<FirmwareVersion>().Where(f => f.RemovedAtUtc == null);

        return AnyAsync(
            p => p.ConnectionProfileId == null
                && !models.Any(m => m.DeviceModelId == p.DeviceModelId && m.ConnectionProfileId != null)
                && !models.Any(m => m.DeviceModelId == p.DeviceModelId
                    && m.FirmwareConnections.Any(c => c.FirmwareVersionId == p.ExpectedFirmwareId
                        && liveFirmware.Any(f => f.FirmwareVersionId == c.FirmwareVersionId))),
            cancellationToken);
    }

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

    public Task<IReadOnlyCollection<DeviceProfile>> GetLiveWithoutModelAsync(CancellationToken cancellationToken = default)
        => ReadableAsync(p => p.DeviceModelId == null, cancellationToken);

    public Task<IReadOnlyCollection<DeviceProfile>> GetLiveAsync(CancellationToken cancellationToken = default)
        => ReadableAsync(_ => true, cancellationToken);

    public async Task<IReadOnlyCollection<DeviceProfile>> GetByModelAsync(DeviceModelReference modelId, CancellationToken cancellationToken = default)
    {
        // Local first: a profile added or attached earlier in this unit of work is not (as it now is) in the database.
        List<DeviceProfile> found = [.. Set.Local.Where(p => p.DeviceModelId == modelId && Live(p))];
        // The database half goes through ReadableAsync, so a profile whose keys cannot be read is left out rather than
        // failing a model profile's save.
        IReadOnlyCollection<DeviceProfile> stored = await ReadableAsync(p => p.DeviceModelId == modelId, cancellationToken);

        // The query matched the stored model; a profile tracked here answers with its own, so one moved to another model
        // earlier in this unit of work is not the model's any more.
        found.AddRange(stored.Where(p => p.DeviceModelId == modelId && !found.Contains(p)));

        return found;
    }

    public async Task<IReadOnlyCollection<DeviceProfile>> GetByGatewaysAsync(
        IReadOnlyCollection<DeviceReference> gatewayDeviceIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(gatewayDeviceIds);

        if (gatewayDeviceIds.Count == 0)
        {
            return [];
        }

        // As GetByModelAsync: local first, and a stored match counts only while the tracked profile still agrees.
        HashSet<DeviceReference> wanted = [.. gatewayDeviceIds];
        List<DeviceReference> parameter = [.. wanted];
        HashSet<DeviceProfile> found = new(ReferenceEqualityComparer.Instance);
        found.UnionWith(Set.Local.Where(p => IsUnder(p) && Live(p)));
        found.UnionWith((await ReadableAsync(p => p.GatewayDeviceId != null && parameter.Contains(p.GatewayDeviceId), cancellationToken)).Where(IsUnder));

        return found;

        bool IsUnder(DeviceProfile profile) => profile.GatewayDeviceId is { } gateway && wanted.Contains(gateway);
    }

    public async Task<IReadOnlyDictionary<DeviceReference, DeviceModelReference>> GetModelsOfAsync(
        IReadOnlyCollection<DeviceReference> deviceIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(deviceIds);

        Dictionary<DeviceReference, DeviceModelReference> found = [];

        if (deviceIds.Count == 0)
        {
            return found;
        }

        HashSet<DeviceReference> wanted = [.. deviceIds];
        List<DeviceReference> parameter = [.. wanted];
        List<EntityEntry<DeviceProfile>> tracked = [.. LiveTracked.Entries(Set)];
        HashSet<DeviceProfileId> trackedIds = [.. tracked.Select(entry => entry.Entity.Id)];

        // A projection, as in SystemTitleHoldersAsync: a gateway whose keys cannot be read still has a model.
        var stored = await Set.AsNoTracking()
            .Where(p => p.DeviceModelId != null && parameter.Contains(p.DeviceId))
            .Select(p => new { p.Id, p.DeviceId, p.DeviceModelId })
            .ToListAsync(cancellationToken);

        foreach (var row in stored.Where(row => !trackedIds.Contains(row.Id)))
        {
            found[row.DeviceId] = row.DeviceModelId!;
        }

        foreach (EntityEntry<DeviceProfile> entry in tracked)
        {
            if (entry.Entity.DeviceModelId is { } modelId && wanted.Contains(entry.Entity.DeviceId) && LiveTracked.IsLive(entry))
            {
                found[entry.Entity.DeviceId] = modelId;
            }
        }

        return found;
    }

    public Task<bool> IsTakenByOtherAsync(LogicalDeviceName key, DeviceProfileId exceptId, CancellationToken cancellationToken = default)
        => AnyAsync(p => p.LogicalDeviceName == key && p.Id != exceptId, cancellationToken);

    // The soft-delete filter keeps the query to live rows.
    public Task<bool> IsSystemTitleTakenByOtherAsync(SystemTitle title, DeviceProfileId exceptId, CancellationToken cancellationToken = default)
        => AnyAsync(p => p.SystemTitle == title && p.Id != exceptId, cancellationToken);

    // As above, live rows only.
    public Task<bool> IsGatewayAddressTakenByOtherAsync(
        DeviceReference gatewayDeviceId,
        GatewayNetworkId networkId,
        GatewayPhysicalAddress address,
        DeviceProfileId exceptId,
        CancellationToken cancellationToken = default)
        => AnyAsync(
            p => p.GatewayDeviceId == gatewayDeviceId
                && p.GatewayNetworkId == networkId
                && p.GatewayPhysicalAddress == address
                && p.Id != exceptId,
            cancellationToken);

    public async Task<IReadOnlyCollection<SystemTitleHolder>> SystemTitleHoldersAsync(
        IReadOnlyCollection<SystemTitle> titles, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(titles);

        if (titles.Count == 0)
        {
            return [];
        }

        HashSet<SystemTitle> wanted = [.. titles];
        List<SystemTitle> parameter = [.. wanted];
        List<EntityEntry<DeviceProfile>> tracked = [.. LiveTracked.Entries(Set)];
        HashSet<DeviceProfileId> trackedIds = [.. tracked.Select(entry => entry.Entity.Id)];

        // A projection: no key column is read, so a profile whose keys cannot be read takes part like any other.
        var stored = await Set.AsNoTracking()
            .Where(p => p.SystemTitle != null && parameter.Contains(p.SystemTitle))
            .Select(p => new { p.Id, p.SystemTitle })
            .ToListAsync(cancellationToken);

        return
        [
            .. stored.Where(row => !trackedIds.Contains(row.Id)).Select(row => new SystemTitleHolder(row.Id, row.SystemTitle!)),
            .. tracked
                .Where(entry => entry.Entity.SystemTitle is { } title && wanted.Contains(title) && LiveTracked.IsLive(entry))
                .Select(entry => new SystemTitleHolder(entry.Entity.Id, entry.Entity.SystemTitle!)),
        ];
    }

    public async Task<IReadOnlyCollection<DeviceProfile>> GetWaitingForSystemTitleAsync(CancellationToken cancellationToken = default)
    {
        List<DeviceProfile> found = [.. Set.Local.Where(p => p.PendingReason == DeviceProfilePendingReason.SystemTitleInUse && Live(p))];
        IReadOnlyCollection<DeviceProfile> stored =
            await ReadableAsync(p => p.PendingReason == DeviceProfilePendingReason.SystemTitleInUse, cancellationToken);

        found.AddRange(stored.Where(p => p.PendingReason == DeviceProfilePendingReason.SystemTitleInUse && !found.Contains(p)));

        return found;
    }

    public SystemTitle? StoredSystemTitleOf(DeviceProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        EntityEntry<DeviceProfile> entry = LiveTracked.EntryOf(Set, profile);

        return entry.State is EntityState.Added or EntityState.Detached ? null : entry.Property(p => p.SystemTitle).OriginalValue;
    }

    public async Task<IReadOnlySet<LogicalDeviceName>> NamesTakenAsync(
        IReadOnlyCollection<LogicalDeviceName> names, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(names);

        if (names.Count == 0)
        {
            return new HashSet<LogicalDeviceName>();
        }

        HashSet<LogicalDeviceName> wanted = [.. names];
        List<LogicalDeviceName> parameter = [.. wanted];
        List<EntityEntry<DeviceProfile>> tracked = [.. LiveTracked.Entries(Set)];
        HashSet<DeviceProfileId> trackedIds = [.. tracked.Select(entry => entry.Entity.Id)];

        var stored = await Set.AsNoTracking()
            .Where(p => p.LogicalDeviceName != null && parameter.Contains(p.LogicalDeviceName))
            .Select(p => new { p.Id, p.LogicalDeviceName })
            .ToListAsync(cancellationToken);

        return new HashSet<LogicalDeviceName>(
        [
            .. stored.Where(row => !trackedIds.Contains(row.Id)).Select(row => row.LogicalDeviceName!),
            .. tracked
                .Where(entry => entry.Entity.LogicalDeviceName is { } name && wanted.Contains(name) && LiveTracked.IsLive(entry))
                .Select(entry => entry.Entity.LogicalDeviceName!),
        ]);
    }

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

    private async Task<IReadOnlyCollection<DeviceProfile>> ReadableAsync(
        Expression<Func<DeviceProfile, bool>> filter, CancellationToken cancellationToken)
    {
        try
        {
            return [.. (await Set.Where(filter).ToListAsync(cancellationToken)).Where(Live)];
        }
        catch (CryptographicException)
        {
            // Loading a profile unprotects its keys, and one whose keys cannot be read (a key ring lost, a damaged value)
            // fails the whole query. That profile alone is left out (and named in the log), so it cannot keep every other one
            // from Sync. The ids come first and each profile is loaded alone only now, after the batch failed, so the common
            // case costs one query.
            List<DeviceProfileId> ids = await Set.Where(filter).Select(p => p.Id).ToListAsync(cancellationToken);
            List<DeviceProfile> readable = [];

            foreach (DeviceProfileId id in ids)
            {
                try
                {
                    if (await Set.SingleOrDefaultAsync(p => p.Id == id, cancellationToken) is { } profile && Live(profile))
                    {
                        readable.Add(profile);
                    }
                }
                catch (CryptographicException)
                {
                    LogKeysUnreadable(logger, id.Value);
                }
            }

            return readable;
        }
    }

    private bool Live(DeviceProfile profile) => LiveTracked.IsLive(Set, profile);

    [LoggerMessage(EventName = "device-communication.keys.unreadable", Level = LogLevel.Warning,
        Message = "device-communication.keys.unreadable: the keys of device profile {ProfileId} cannot be unprotected with this host's key ring; it is left out.")]
    private static partial void LogKeysUnreadable(ILogger logger, Guid profileId);
}
