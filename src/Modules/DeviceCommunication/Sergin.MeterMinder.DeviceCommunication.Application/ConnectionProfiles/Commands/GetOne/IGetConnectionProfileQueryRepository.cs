using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.GetOne;

public interface IGetConnectionProfileQueryRepository
{
    Task<Versioned<ConnectionProfileQueryResponse>?> GetConnectionProfileById(ConnectionProfileId id, CancellationToken cancellationToken = default);
}
