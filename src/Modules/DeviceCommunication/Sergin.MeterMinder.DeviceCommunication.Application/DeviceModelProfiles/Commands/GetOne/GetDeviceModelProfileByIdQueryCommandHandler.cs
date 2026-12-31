using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetOne;

// The version goes out beside the response, through the scope's ConcurrencyContext, never on the record.
internal sealed class GetDeviceModelProfileByIdQueryCommandHandler(IGetDeviceModelProfileQueryRepository repository, ConcurrencyContext concurrency)
    : VersionedQueryHandler<GetDeviceModelProfileByIdQueryCommand, DeviceModelProfileQueryResponse>(concurrency)
{
    public override async Task<ErrorOr<Versioned<DeviceModelProfileQueryResponse>>> HandleVersioned(
        GetDeviceModelProfileByIdQueryCommand request, CancellationToken cancellationToken)
    {
        Versioned<DeviceModelProfileQueryResponse>? res = await repository.GetDeviceModelProfileById(request.Id, cancellationToken);

        if (res is null)
        {
            return Error.NotFound();
        }

        return res;
    }
}
