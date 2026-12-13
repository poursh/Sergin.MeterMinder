using MediatR;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The page's header: DeviceManagement's answer for the device (its id text, and whether the caller reaches it), then the
/// device's live profile and the keys of its standard's catalog. A device without a live profile is still answered, with no
/// profile, so the page can say so.
/// </summary>
internal sealed class GetCosemPageQueryCommandHandler(ISender sender, ICosemRequestQueryRepository repository)
    : IQueryHandler<GetCosemPageQueryCommand, CosemPageResponse>
{
    public async Task<ErrorOr<CosemPageResponse>> Handle(GetCosemPageQueryCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        ErrorOr<DeviceQueryResponse> device = await CosemDeviceReach.CheckAsync(sender, request.DmDeviceId, cancellationToken);
        if (device.IsError)
        {
            return device.Errors;
        }

        CosemProfileRow? profile = await repository.GetProfileByDeviceAsync(request.DmDeviceId, cancellationToken);
        if (profile is null)
        {
            return new CosemPageResponse(null, device.Value.DeviceId, null, null, null, null, []);
        }

        return new CosemPageResponse(
            new DeviceProfileId(profile.Id),
            device.Value.DeviceId,
            profile.Standard,
            profile.Status,
            profile.PendingReason,
            profile.LastReadAtUtc,
            [.. DeviceStandards.Get(profile.Standard).Catalog.Entries.Select(entry => entry.Key)]);
    }
}
