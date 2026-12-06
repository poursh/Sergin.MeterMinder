using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetOne;

// The version goes out beside the response, through the scope's ConcurrencyContext, never on the record.
internal sealed class GetMeterProfileByIdQueryCommandHandler(IGetMeterProfileQueryRepository repository, ConcurrencyContext concurrency)
    : VersionedQueryHandler<GetMeterProfileByIdQueryCommand, MeterProfileQueryResponse>(concurrency)
{
    public override async Task<ErrorOr<Versioned<MeterProfileQueryResponse>>> HandleVersioned(
        GetMeterProfileByIdQueryCommand request, CancellationToken cancellationToken)
    {
        Versioned<MeterProfileQueryResponse>? res = await repository.GetMeterProfileById(request.Id, cancellationToken);

        if (res is null)
        {
            return Error.NotFound();
        }

        return res;
    }
}
