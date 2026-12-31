using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.GetOne;

// The version goes out beside the response, through the scope's ConcurrencyContext, never on the record.
internal sealed class GetConnectionProfileByIdQueryCommandHandler(IGetConnectionProfileQueryRepository repository, ConcurrencyContext concurrency)
    : VersionedQueryHandler<GetConnectionProfileByIdQueryCommand, ConnectionProfileQueryResponse>(concurrency)
{
    public override async Task<ErrorOr<Versioned<ConnectionProfileQueryResponse>>> HandleVersioned(
        GetConnectionProfileByIdQueryCommand request, CancellationToken cancellationToken)
    {
        Versioned<ConnectionProfileQueryResponse>? res = await repository.GetConnectionProfileById(request.Id, cancellationToken);

        if (res is null)
        {
            return Error.NotFound();
        }

        return res;
    }
}
