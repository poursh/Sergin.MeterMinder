using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetOne;

public interface IGetMeterProfileQueryRepository
{
    Task<Versioned<MeterProfileQueryResponse>?> GetMeterProfileById(MeterProfileId id, CancellationToken cancellationToken = default);
}
