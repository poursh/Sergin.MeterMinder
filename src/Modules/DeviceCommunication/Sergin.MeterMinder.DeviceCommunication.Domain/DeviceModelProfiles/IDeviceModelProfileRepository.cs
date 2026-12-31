using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Domain.Repositories;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;

public interface IDeviceModelProfileRepository : IRepository<DeviceModelProfile, DeviceModelProfileId>
{
    /// <summary>
    /// The live profile of a model, if one is open: one added or changed earlier in this unit of work first, then the
    /// database; <c>ix_device_model_profile_device_model_id</c> allows at most one.
    /// </summary>
    Task<DeviceModelProfile?> GetByModelAsync(DeviceModelReference modelId, CancellationToken cancellationToken = default);

    /// <summary>The live profiles of the models that have one, found the way <see cref="GetByModelAsync"/> finds one.</summary>
    Task<IReadOnlyDictionary<DeviceModelReference, DeviceModelProfile>> GetByModelsAsync(
        IReadOnlyCollection<DeviceModelReference> modelIds, CancellationToken cancellationToken = default);

    /// <summary>Whether a live model profile uses the connection profile, as its own or for a firmware version: one that does cannot be deleted.</summary>
    Task<bool> AnyUsingConnectionProfileAsync(ConnectionProfileId id, CancellationToken cancellationToken = default);
}
