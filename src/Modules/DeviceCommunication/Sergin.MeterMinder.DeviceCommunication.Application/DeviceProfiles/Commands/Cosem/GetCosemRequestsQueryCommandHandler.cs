using MediatR;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Securities.Users;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// A page of the profile's requests and the current one, each named with its requester's display name (the short id when
/// the directory does not know the person). A retired profile, or one whose device the caller does not reach in
/// DeviceManagement, is not found; a caller without the COSEM read right on the current scope is refused after that.
/// </summary>
internal sealed class GetCosemRequestsQueryCommandHandler(
    ISender sender, ICosemRequestQueryRepository repository, DeviceProfileScopeCheck scope, IUserDirectory users)
    : IQueryHandler<GetCosemRequestsQueryCommand, CosemRequestsResponse>
{
    public async Task<ErrorOr<CosemRequestsResponse>> Handle(GetCosemRequestsQueryCommand request, CancellationToken cancellationToken)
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

        CosemRequestPage page = await repository.GetRequestsAsync(request.Id, request.RunId, request.Page, request.PageSize, cancellationToken);

        Guid[] requesters =
        [
            .. page.Items.Append(page.Current).Append(page.LatestFinished).OfType<CosemRequestRow>()
                .Select(row => row.RequestedByUserId).Distinct(),
        ];
        IReadOnlyDictionary<Guid, string> names = await users.GetDisplayNamesAsync(requesters, cancellationToken);

        return new CosemRequestsResponse(
            [.. page.Items.Select(row => Item(row, names))],
            page.TotalCount,
            page.Current is { } current ? Item(current, names) : null,
            page.LatestFinished is { } finished ? Item(finished, names) : null);
    }

    private static CosemRequestItem Item(CosemRequestRow row, IReadOnlyDictionary<Guid, string> names) => new(
        row.Id,
        row.CatalogEntry,
        row.Operation,
        (ushort)row.ClassId,
        row.Obis,
        (byte)row.Index,
        row.Status,
        row.ResultCode,
        row.ResultXml,
        row.Error,
        names.GetValueOrDefault(row.RequestedByUserId) ?? row.RequestedByUserId.ToString("N")[..8],
        row.RequestedAtUtc,
        row.CompletedAtUtc,
        CosemAccessSelection.Read((byte?)row.AccessSelector, row.AccessXml),
        CosemAccessSelection.ReadMeter((byte?)row.AccessSelector, row.AccessXml));
}
