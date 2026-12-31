using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetOne;

// The version goes out beside the response, through the scope's ConcurrencyContext, never on the record. The profile is unscoped, so it
// is read through its device, with the refusals of the read by device (GetDeviceProfileByDeviceIdQueryCommandHandler): out of reach
// reads as missing, and the read right must hold on the device's scope, not on any scope.
internal sealed class GetDeviceProfileByIdQueryCommandHandler(
    IGetDeviceProfileQueryRepository repository,
    DeviceProfileScopeCheck scopeCheck,
    ConcurrencyContext concurrency)
    : VersionedQueryHandler<GetDeviceProfileByIdQueryCommand, DeviceProfileQueryResponse>(concurrency)
{
    public override async Task<ErrorOr<Versioned<DeviceProfileQueryResponse>>> HandleVersioned(
        GetDeviceProfileByIdQueryCommand request, CancellationToken cancellationToken)
    {
        Versioned<DeviceProfileQueryResponse>? res = await repository.GetDeviceProfileById(request.Id, cancellationToken);

        if (res is null)
        {
            return Error.NotFound();
        }

        ErrorOr<DeviceQueryResponse> reach = await scopeCheck.ReadableDeviceAsync(res.Value.DeviceId, cancellationToken);

        if (reach.IsError)
        {
            return reach.Errors;
        }

        // Only the read by device names the gateway and tells its state.
        return res with { Value = res.Value with { GatewayConnected = null } };
    }
}
