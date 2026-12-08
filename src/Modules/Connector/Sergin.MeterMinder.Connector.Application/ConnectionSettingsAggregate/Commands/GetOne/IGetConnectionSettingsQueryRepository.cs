using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetOne;

public interface IGetConnectionSettingsQueryRepository
{
    Task<Versioned<ConnectionSettingsQueryResponse>?> GetConnectionSettingsById(ConnectionSettingsId id, CancellationToken cancellationToken = default);
}
