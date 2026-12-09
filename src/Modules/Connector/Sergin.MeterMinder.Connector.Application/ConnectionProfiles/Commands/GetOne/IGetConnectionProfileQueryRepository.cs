using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.GetOne;

public interface IGetConnectionProfileQueryRepository
{
    Task<Versioned<ConnectionProfileQueryResponse>?> GetConnectionProfileById(ConnectionProfileId id, CancellationToken cancellationToken = default);
}
