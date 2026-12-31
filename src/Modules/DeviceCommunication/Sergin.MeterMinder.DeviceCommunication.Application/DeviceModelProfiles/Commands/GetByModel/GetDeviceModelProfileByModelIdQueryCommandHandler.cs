using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;
using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetByModel;

// Model profiles are unscoped and the model catalog is global: the pipeline's read permission is the whole check.
internal sealed class GetDeviceModelProfileByModelIdQueryCommandHandler(
    IGetDeviceModelProfileByModelQueryRepository repository, ConcurrencyContext concurrency)
    : VersionedQueryHandler<GetDeviceModelProfileByModelIdQueryCommand, DeviceModelConnectionResponse>(concurrency)
{
    public override async Task<ErrorOr<Versioned<DeviceModelConnectionResponse>>> HandleVersioned(
        GetDeviceModelProfileByModelIdQueryCommand request, CancellationToken cancellationToken)
    {
        Versioned<DeviceModelConnectionResponse>? res = await repository.GetDeviceModelProfileByModel(request.DmDeviceModelId, cancellationToken);

        if (res is null)
        {
            return Error.NotFound(DeviceModelProfileErrorCodes.NotOpened, "No connection profile has been opened for this device model.");
        }

        return res;
    }
}
