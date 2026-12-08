using Sergin.SharedKernel.Domain.Repositories;

namespace Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;

public interface IConnectionSettingsRepository : IRepository<ConnectionSettings, ConnectionSettingsId>, IUniqueKeyRepository<ConnectionSettingsName>
{
    /// <summary>The live default record, if one is marked; <c>ex_connection_settings_one_default</c> allows at most one.</summary>
    Task<ConnectionSettings?> GetDefaultAsync(CancellationToken cancellationToken = default);

    /// <summary>The live record that is the default for the device model, if one maps it.</summary>
    Task<ConnectionSettings?> GetForModelAsync(Guid deviceModelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a live record other than <paramref name="exceptId"/> already uses <paramref name="key"/> — <c>IsTakenAsync</c>
    /// for an update. Advisory: the partial unique index <c>ix_connection_settings_name</c> is the guarantee.
    /// </summary>
    Task<bool> IsTakenByOtherAsync(ConnectionSettingsName key, ConnectionSettingsId exceptId, CancellationToken cancellationToken = default);
}
