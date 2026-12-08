using Sergin.SharedKernel.Application.Events;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Events;

/// <summary>
/// Keeps one live default: when a record becomes the default, the record that was the default until now is cleared. It runs
/// inside the save that made the new default, on the same context, so both changes are written together; the deferred exclusion
/// constraint <c>ex_connection_settings_one_default</c> is the guarantee under a race.
/// </summary>
internal sealed class ClearPreviousDefaultHandler(IConnectionSettingsRepository repository) : IDomainEventHandler<ConnectionSettingsMadeDefault>
{
    public async Task Handle(ConnectionSettingsMadeDefault domainEvent, CancellationToken cancellationToken)
    {
        ConnectionSettings? previous = await repository.GetDefaultAsync(cancellationToken);

        if (previous is not null && previous.Id != domainEvent.SettingsId)
        {
            previous.ClearDefault();
        }
    }
}
