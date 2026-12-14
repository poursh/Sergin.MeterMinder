using MediatR;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The profile's stored object list. A retired profile, or one whose device the caller does not reach in DeviceManagement,
/// is not found.
/// </summary>
internal sealed class GetCosemObjectListQueryCommandHandler(ISender sender, ICosemRequestQueryRepository repository)
    : IQueryHandler<GetCosemObjectListQueryCommand, CosemObjectListResponse>
{
    public async Task<ErrorOr<CosemObjectListResponse>> Handle(GetCosemObjectListQueryCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await repository.GetDmDeviceIdAsync(request.Id, cancellationToken) is not { } dmDeviceId)
        {
            return Error.NotFound();
        }

        ErrorOr<DeviceQueryResponse> device = await CosemDeviceReach.CheckAsync(sender, dmDeviceId, cancellationToken);
        if (device.IsError)
        {
            return device.Errors;
        }

        return await repository.GetObjectListAsync(request.Id, cancellationToken);
    }
}
