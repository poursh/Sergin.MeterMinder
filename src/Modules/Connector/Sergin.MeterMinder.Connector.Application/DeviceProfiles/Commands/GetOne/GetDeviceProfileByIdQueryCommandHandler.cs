using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.GetOne;

// The version goes out beside the response, through the scope's ConcurrencyContext, never on the record.
internal sealed class GetDeviceProfileByIdQueryCommandHandler(IGetDeviceProfileQueryRepository repository, ConcurrencyContext concurrency)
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

        // Nothing here asks DM whether the caller may see the gateway.
        return res with { Value = res.Value with { GatewayConnected = null } };
    }
}
