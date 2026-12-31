using Sergin.SharedKernel.Application.Events;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Events;

/// <summary>
/// Keeps one live default: when a record becomes the default, the record that was the default until now is cleared. It runs
/// inside the save that made the new default, on the same context, so both changes are written together; the deferred exclusion
/// constraint <c>ex_connection_profile_one_default</c> is the guarantee under a race.
/// </summary>
internal sealed class ClearPreviousDefaultHandler(IConnectionProfileRepository repository) : IDomainEventHandler<ConnectionProfileMadeDefault>
{
    public async Task Handle(ConnectionProfileMadeDefault domainEvent, CancellationToken cancellationToken)
    {
        ConnectionProfile? previous = await repository.GetDefaultAsync(cancellationToken);

        if (previous is not null && previous.Id != domainEvent.SettingsId)
        {
            previous.ClearDefault();
        }
    }
}
