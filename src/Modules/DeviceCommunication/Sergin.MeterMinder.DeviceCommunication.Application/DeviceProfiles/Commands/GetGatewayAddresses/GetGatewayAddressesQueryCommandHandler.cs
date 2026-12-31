using MediatR;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetGatewayAddresses;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetGatewayMeters;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetGatewayAddresses;

// DM says which of the gateway's meters the caller sees, and what they are called; the profiles say the rest. A meter DM has
// registered and the Connector has not copied yet is left out: an address for it would be refused.
internal sealed class GetGatewayAddressesQueryCommandHandler(
    IGetGatewayAddressesQueryRepository repository,
    DeviceProfileScopeCheck scopeCheck,
    ISender sender) : IQueryHandler<GetGatewayAddressesQueryCommand, IReadOnlyList<GatewayAddressItem>>
{
    public async Task<ErrorOr<IReadOnlyList<GatewayAddressItem>>> Handle(
        GetGatewayAddressesQueryCommand request, CancellationToken cancellationToken)
    {
        ErrorOr<GatewayMetersResponse> reached =
            await sender.Send(new GetGatewayMetersQueryCommand(new DeviceIntenralId(request.GatewayDeviceId)), cancellationToken);

        if (reached.IsError)
        {
            return reached.FirstError.Type is ErrorType.NotFound or ErrorType.Forbidden ? Error.NotFound() : reached.Errors;
        }

        if (!await scopeCheck.HoldsOnCurrentScopeAsync(DeviceProfilePermissions.Read, cancellationToken))
        {
            return Error.Forbidden(
                DeviceProfileErrorCodes.NotPermittedOnScope, DeviceProfileTexts.ProfileNotPermittedOnScope.Detail.Default);
        }

        IReadOnlyList<GatewayMeterItem> meters = reached.Value.Meters;
        var rows =
            (await repository.GetGatewayAddressesAsync(request.GatewayDeviceId, [.. meters.Select(meter => meter.Id)], cancellationToken))
            .ToDictionary(row => row.DeviceId);

        List<GatewayAddressItem> items = [];

        foreach (GatewayMeterItem meter in meters)
        {
            if (rows.TryGetValue(meter.Id, out GatewayAddressRow? row))
            {
                items.Add(new GatewayAddressItem(
                    row.ProfileId, meter.Id, meter.DeviceId, (byte?)row.NetworkId, row.PhysicalAddress, row.Status, row.Version));
            }
        }

        return items;
    }
}
