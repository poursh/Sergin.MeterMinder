using Sergin.SharedKernel.Domain.Repositories;

namespace Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;

public interface IConnectionProfileRepository : IRepository<ConnectionProfile, ConnectionProfileId>, IUniqueKeyRepository<ConnectionProfileName>
{
    /// <summary>The live default record, if one is marked; <c>ex_connection_profile_one_default</c> allows at most one.</summary>
    Task<ConnectionProfile?> GetDefaultAsync(CancellationToken cancellationToken = default);

    /// <summary>The live record that is the default for the device model, if one maps it.</summary>
    Task<ConnectionProfile?> GetForModelAsync(Guid deviceModelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a live record other than <paramref name="exceptId"/> already uses <paramref name="key"/> — <c>IsTakenAsync</c>
    /// for an update. Advisory: the partial unique index <c>ix_connection_profile_name</c> is the guarantee.
    /// </summary>
    Task<bool> IsTakenByOtherAsync(ConnectionProfileName key, ConnectionProfileId exceptId, CancellationToken cancellationToken = default);
}
