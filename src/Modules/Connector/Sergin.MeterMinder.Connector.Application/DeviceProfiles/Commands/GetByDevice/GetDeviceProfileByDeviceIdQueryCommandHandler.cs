using MediatR;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetByDevice;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.GetOne;
using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.GetByDevice;

// Reach first, through DM's GetOne, which publishes DM's version into the scope's ConcurrencyContext; the profile's version is
// published after by VersionedQueryHandler, so it is the one that goes out. Then the read right on the device's scope, which the
// pipeline's check on the unscoped profile cannot give.
internal sealed class GetDeviceProfileByDeviceIdQueryCommandHandler(
    IGetDeviceProfileQueryRepository repository,
    DeviceProfileScopeCheck scopeCheck,
    ISender sender,
    ConcurrencyContext concurrency)
    : VersionedQueryHandler<GetDeviceProfileByDeviceIdQueryCommand, DeviceProfileQueryResponse>(concurrency)
{
    public override async Task<ErrorOr<Versioned<DeviceProfileQueryResponse>>> HandleVersioned(
        GetDeviceProfileByDeviceIdQueryCommand request, CancellationToken cancellationToken)
    {
        ErrorOr<DeviceManagement.Application.Contracts.Devices.Commands.GetOne.DeviceQueryResponse> reach =
            await CosemDeviceReach.CheckAsync(sender, request.DmDeviceId, cancellationToken);

        if (reach.IsError)
        {
            return reach.Errors;
        }

        if (!await scopeCheck.HoldsOnCurrentScopeAsync(DeviceProfilePermissions.Read, cancellationToken))
        {
            return Error.Forbidden(
                DeviceProfileErrorCodes.NotPermittedOnScope, DeviceProfileTexts.ProfileNotPermittedOnScope.Detail.Default);
        }

        Versioned<DeviceProfileQueryResponse>? res = await repository.GetDeviceProfileByDevice(request.DmDeviceId, cancellationToken);

        if (res is null)
        {
            return Error.NotFound(DeviceProfileErrorCodes.NotOpened, "No connection profile has been opened for this device.");
        }

        // The gateway's name comes from DM, which gives it only to a caller who can see the gateway; the Connector's own copy of it
        // knows no scope. A link the two modules do not agree on yet has no name either. Without the name, no state of it.
        DeviceProfileQueryResponse profile = res.Value;
        string? gateway = profile.GatewayDeviceId == reach.Value.GatewayId ? reach.Value.GatewayDeviceId : null;

        return res with
        {
            Value = profile with { GatewayDeviceIdText = gateway, GatewayConnected = gateway is null ? null : profile.GatewayConnected },
        };
    }
}
