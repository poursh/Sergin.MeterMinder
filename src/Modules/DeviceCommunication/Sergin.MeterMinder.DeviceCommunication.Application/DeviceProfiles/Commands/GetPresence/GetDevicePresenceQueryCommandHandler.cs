using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetPresence;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetPresence;

// The same refusals as the read of the whole profile (GetDeviceProfileByDeviceIdQueryCommandHandler), so a page that may not read the
// one may not read the other.
internal sealed class GetDevicePresenceQueryCommandHandler(
    IGetDevicePresenceQueryRepository repository,
    DeviceProfileScopeCheck scopeCheck) : IQueryHandler<GetDevicePresenceQueryCommand, DevicePresenceQueryResponse>
{
    public async Task<ErrorOr<DevicePresenceQueryResponse>> Handle(GetDevicePresenceQueryCommand request, CancellationToken cancellationToken)
    {
        ErrorOr<DeviceQueryResponse> reach = await scopeCheck.ReadableDeviceAsync(request.DmDeviceId, cancellationToken);

        if (reach.IsError)
        {
            return reach.Errors;
        }

        if (await repository.GetDevicePresenceAsync(request.DmDeviceId, cancellationToken) is not { } presence)
        {
            return Error.NotFound(DeviceProfileErrorCodes.NotOpened, "No connection profile has been opened for this device.");
        }

        // DM names the gateway only to a caller who can see it.
        bool gatewaySeen = presence.GatewayDeviceId == reach.Value.GatewayId && reach.Value.GatewayDeviceId is not null;

        return gatewaySeen ? presence : presence with { GatewayConnected = null };
    }
}
