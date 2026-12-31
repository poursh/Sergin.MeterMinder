using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.GetOne;

// Model catalog data is global: the pipeline's read permission is the whole check.
internal sealed class GetFirmwareObjectListQueryCommandHandler(IFirmwareObjectListQueryRepository repository, ConcurrencyContext concurrency)
    : VersionedQueryHandler<GetFirmwareObjectListQueryCommand, FirmwareObjectListResponse>(concurrency)
{
    public override async Task<ErrorOr<Versioned<FirmwareObjectListResponse>>> HandleVersioned(
        GetFirmwareObjectListQueryCommand request, CancellationToken cancellationToken)
    {
        Versioned<FirmwareObjectListResponse>? list = await repository.GetAsync(request.Id, cancellationToken);

        if (list is null)
        {
            return Error.NotFound();
        }

        return list;
    }
}
