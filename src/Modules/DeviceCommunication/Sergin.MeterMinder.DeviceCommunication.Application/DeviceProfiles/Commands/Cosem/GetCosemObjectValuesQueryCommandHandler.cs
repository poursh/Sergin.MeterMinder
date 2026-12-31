using MediatR;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The latest successful Get of each attribute of one object. A retired profile, or one whose device the caller does not reach
/// in DeviceManagement, is not found; a caller without the COSEM read right on the current scope is refused after that.
/// </summary>
internal sealed class GetCosemObjectValuesQueryCommandHandler(ISender sender, ICosemRequestQueryRepository repository, DeviceProfileScopeCheck scope)
    : IQueryHandler<GetCosemObjectValuesQueryCommand, CosemObjectValuesResponse>
{
    public async Task<ErrorOr<CosemObjectValuesResponse>> Handle(
        GetCosemObjectValuesQueryCommand request, CancellationToken cancellationToken)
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

        if (await CosemDeviceReach.CheckReadRightAsync(scope, cancellationToken) is { } refused)
        {
            return refused;
        }

        ErrorOr<byte[]> obis = Obis.Parse(request.Obis);
        if (obis.IsError)
        {
            return obis.Errors;
        }

        return new CosemObjectValuesResponse(await repository.GetLatestValuesAsync(request.Id, request.ClassId, Obis.Format(obis.Value), cancellationToken));
    }
}
