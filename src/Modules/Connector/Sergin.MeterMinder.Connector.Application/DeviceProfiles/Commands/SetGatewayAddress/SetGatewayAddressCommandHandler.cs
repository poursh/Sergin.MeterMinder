using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.SetGatewayAddress;

// The validator has checked the address and that the device is under a gateway, on the profile this handler loads again (one
// tracked copy). A gateway changed since then fails the save as a stale version.
internal sealed class SetGatewayAddressCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IDeviceProfileRepository repository) : ICommandHandler<SetGatewayAddressCommand, SetGatewayAddressCommandResponse>
{
    public async Task<ErrorOr<SetGatewayAddressCommandResponse>> Handle(SetGatewayAddressCommand request, CancellationToken cancellationToken)
    {
        DeviceProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        ErrorOr<GatewayPhysicalAddress> address = GatewayPhysicalAddress.FromHex(request.PhysicalAddressHex);

        if (address.IsError)
        {
            return address.Errors;
        }

        var networkId = new GatewayNetworkId(request.NetworkId);

        if (profile.GatewayNetworkId != networkId || profile.GatewayPhysicalAddress != address.Value)
        {
            profile.SetGatewayAddress(networkId, address.Value);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueKeyConflictException exception) when (exception.ConstraintName == IConnectorUnitOfWork.GatewayAddressIndex)
        {
            // Another meter took the address after the validator looked. The pipeline's own answer to a duplicate save names no
            // value; this one says what the validator would have.
            return Taken(networkId, address.Value);
        }

        return new SetGatewayAddressCommandResponse(profile.Id.Value);
    }

    private static Error Taken(GatewayNetworkId networkId, GatewayPhysicalAddress address) => Error.Validation(
        nameof(SetGatewayAddressCommand.PhysicalAddressHex),
        $"Another meter of this Gateway/DCU already has the address {address} on network {networkId.Value}.",
        ErrorText.Of(
            DeviceProfileTexts.GatewayAddressTaken.Key.Value,
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["Address"] = address.ToString(), ["NetworkId"] = networkId.Value }));
}
