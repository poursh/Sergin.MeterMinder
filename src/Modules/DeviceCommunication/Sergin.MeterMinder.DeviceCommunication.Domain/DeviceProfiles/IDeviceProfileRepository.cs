using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Repositories;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

public interface IDeviceProfileRepository : IRepository<DeviceProfile, DeviceProfileId>, IUniqueKeyRepository<LogicalDeviceName>
{
    /// <summary>The live profile of a device, if one is open; <c>ix_device_profile_device_id</c> allows at most one.</summary>
    Task<DeviceProfile?> GetByDeviceAsync(DeviceReference deviceId, CancellationToken cancellationToken = default);

    /// <summary>Whether a live profile uses the settings record: one that does cannot be deleted.</summary>
    Task<bool> AnyUsingSettingsAsync(ConnectionProfileId settingsId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a live profile takes the default connection profile: it names none, and its model has no live profile or one
    /// that names none either. The default cannot go, nor stop being the default, while one does.
    /// </summary>
    Task<bool> AnyInheritingTheDefaultConnectionProfileAsync(CancellationToken cancellationToken = default);

    /// <summary>Whether DeviceManagement deleted the device (a <see cref="RetiredDevice"/> tombstone exists).</summary>
    Task<bool> IsRetiredAsync(DeviceReference deviceId, CancellationToken cancellationToken = default);

    /// <summary>Adds the device's tombstone unless it has one; saved with the caller's unit of work.</summary>
    Task MarkRetiredAsync(DeviceReference deviceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Those of <paramref name="deviceIds"/> that must get no new profile: a profile live or retired (a retired profile is a
    /// retired device, never reopened), or a <see cref="RetiredDevice"/> tombstone.
    /// </summary>
    Task<IReadOnlySet<DeviceReference>> WithProfileOrRetiredAsync(
        IReadOnlyCollection<DeviceReference> deviceIds, CancellationToken cancellationToken = default);

    /// <summary>The live profiles with no model recorded, tracked: Sync fills them from the copy.</summary>
    Task<IReadOnlyCollection<DeviceProfile>> GetLiveWithoutModelAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Every live profile, tracked: Sync re-runs readiness for each. One whose keys this host cannot read is left out (and
    /// logged), as by <see cref="GetLiveWithoutModelAsync"/>.
    /// </summary>
    Task<IReadOnlyCollection<DeviceProfile>> GetLiveAsync(CancellationToken cancellationToken = default);

    /// <summary>The live profiles of the devices of a model, tracked: one added or changed earlier in this unit of work first, then the database.</summary>
    Task<IReadOnlyCollection<DeviceProfile>> GetByModelAsync(DeviceModelReference modelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The live profiles of the meters under any of the gateways, tracked, as this unit of work holds them (as
    /// <see cref="GetByModelAsync"/>). One whose keys this host cannot read is left out and logged.
    /// </summary>
    Task<IReadOnlyCollection<DeviceProfile>> GetByGatewaysAsync(
        IReadOnlyCollection<DeviceReference> gatewayDeviceIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The model each of the devices is on, as this unit of work holds it (as <see cref="SystemTitleHoldersAsync"/>). A device
    /// with no live profile, or whose profile has no model, has no entry.
    /// </summary>
    Task<IReadOnlyDictionary<DeviceReference, DeviceModelReference>> GetModelsOfAsync(
        IReadOnlyCollection<DeviceReference> deviceIds, CancellationToken cancellationToken = default);

    /// <summary>Whether a live profile other than <paramref name="exceptId"/> uses the name — <c>IsTakenAsync</c> for an update.</summary>
    Task<bool> IsTakenByOtherAsync(LogicalDeviceName key, DeviceProfileId exceptId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a live profile other than <paramref name="exceptId"/> holds the system title (advisory:
    /// <c>ix_device_profile_system_title</c> is the guarantee).
    /// </summary>
    Task<bool> IsSystemTitleTakenByOtherAsync(SystemTitle title, DeviceProfileId exceptId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a live profile other than <paramref name="exceptId"/> has the address on that network of the gateway (advisory:
    /// <c>ix_device_profile_gateway_address</c> is the guarantee).
    /// </summary>
    Task<bool> IsGatewayAddressTakenByOtherAsync(
        DeviceReference gatewayDeviceId,
        GatewayNetworkId networkId,
        GatewayPhysicalAddress address,
        DeviceProfileId exceptId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The live profiles holding any of <paramref name="titles"/>, as this unit of work holds them: a tracked profile answers
    /// with its title in memory (and not at all when it is removed or retired), any other with its stored one. One query for
    /// the batch, so a reassessment of many profiles asks once.
    /// </summary>
    Task<IReadOnlyCollection<SystemTitleHolder>> SystemTitleHoldersAsync(
        IReadOnlyCollection<SystemTitle> titles, CancellationToken cancellationToken = default);

    /// <summary>The live profiles Pending <see cref="DeviceProfilePendingReason.SystemTitleInUse"/>, tracked (as <see cref="GetByModelAsync"/>).</summary>
    Task<IReadOnlyCollection<DeviceProfile>> GetWaitingForSystemTitleAsync(CancellationToken cancellationToken = default);

    /// <summary>The system title the profile has in the database (null for one added in this unit of work).</summary>
    SystemTitle? StoredSystemTitleOf(DeviceProfile profile);

    /// <summary>Those of <paramref name="names"/> a live profile holds, as this unit of work holds them (as <see cref="SystemTitleHoldersAsync"/>).</summary>
    Task<IReadOnlySet<LogicalDeviceName>> NamesTakenAsync(
        IReadOnlyCollection<LogicalDeviceName> names, CancellationToken cancellationToken = default);
}

/// <summary>A live profile holding a system title.</summary>
public sealed record SystemTitleHolder(DeviceProfileId ProfileId, SystemTitle SystemTitle) : IValueObject;
