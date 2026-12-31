using MediatR;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The profile's stored object list, compared with its expected firmware's. A retired profile, or one whose device the caller
/// does not reach in DeviceManagement, is not found; a caller without the COSEM read right on the current scope is refused after that.
/// </summary>
internal sealed class GetCosemObjectListQueryCommandHandler(ISender sender, ICosemRequestQueryRepository repository, DeviceProfileScopeCheck scope)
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

        if (await CosemDeviceReach.CheckReadRightAsync(scope, cancellationToken) is { } refused)
        {
            return refused;
        }

        if (await repository.GetObjectListAsync(request.Id, cancellationToken) is not { } row)
        {
            return Error.NotFound();
        }

        CosemObjectRow[]? listed = row.ReadAtUtc is null ? null : [.. row.Objects.Select(o => new CosemObjectRow(o.ClassId, o.Obis, o.Version))];

        return new CosemObjectListResponse(
            row.ReadAtUtc,
            row.Objects,
            new FirmwareComparisonView(
                row.FirmwareVersionId,
                row.Version,
                row.ReportedFirmware,
                row.ReadFirmware,
                row.FirmwareObjects,
                ObjectListComparison.Of(row.FirmwareObjects, listed),
                PromoteRule.Evaluate(row.Version, row.ReportedFirmware, row.ReadAtUtc, row.ReadFirmware)));
    }
}
