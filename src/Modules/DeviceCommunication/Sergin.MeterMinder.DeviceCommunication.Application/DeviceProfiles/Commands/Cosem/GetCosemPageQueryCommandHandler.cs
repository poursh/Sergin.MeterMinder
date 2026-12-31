using MediatR;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The page's header: DeviceManagement's answer for the device (its id text, and whether the caller reaches it), then the
/// device's live profile and the keys of its standard's catalog.
/// A gateway is named only as DeviceManagement names it to this caller. A device without a live profile is still answered, with no
/// profile, so the page can say so.
/// </summary>
internal sealed class GetCosemPageQueryCommandHandler(ISender sender, ICosemRequestQueryRepository repository, DeviceStandardRegistry standards)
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

        // DM's text is null for a gateway out of the caller's reach. Device Communication's copy of the link may be behind DM's: then the
        // text is another gateway's.
        string? gatewayText = profile.GatewayDeviceId is not null && profile.GatewayDeviceId == device.Value.GatewayId
            ? device.Value.GatewayDeviceId
            : null;

        return new CosemPageResponse(
            new DeviceProfileId(profile.Id),
            device.Value.DeviceId,
            profile.Standard,
            profile.Status,
            profile.PendingReason,
            profile.LastReadAtUtc,
            [.. standards.CatalogOf(profile.Standard, profile.Kind).Entries.Select(entry => entry.Key)],
            profile.Kind,
            profile.GatewayDeviceId is not null,
            gatewayText is null ? null : profile.GatewayDeviceId,
            gatewayText,
            profile.LogicalDeviceName);
    }
}
