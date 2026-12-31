using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.SetGatewayAddress;

// The profile's device is in the caller's reach and the caller holds the update right on the current scope
// (DeviceProfileScopeCheck). Then the device must be under a gateway, the address 1 to 32 bytes of hex, and free on that network
// of the gateway (advisory: the unique index is the guarantee, and the handler answers for it with the same error).
internal sealed class SetGatewayAddressCommandValidator : AbstractValidator<SetGatewayAddressCommand>
{
    private readonly IDeviceProfileRepository profiles;

    public SetGatewayAddressCommandValidator(IDeviceProfileRepository profiles, DeviceProfileScopeCheck scope)
    {
        this.profiles = profiles;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(SetGatewayAddressCommand.Id));

        scope.Apply(this, DeviceProfilePermissions.Update);

        scope.WhenCleared(this, () =>
        {
            RuleFor(x => x.Id)
                .MustAsync(async (id, cancellationToken) => await GatewayOfAsync(id, cancellationToken) is not null)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.NotUnderGateway));

            RuleFor(x => x.PhysicalAddressHex)
                .Must(hex => AddressOf(hex) is not null)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.GatewayAddressFormat));

            RuleFor(x => x.PhysicalAddressHex).CustomAsync(RefuseTakenAsync);
        });
    }

    private static GatewayPhysicalAddress? AddressOf(string? hex)
        => hex is not null && GatewayPhysicalAddress.FromHex(hex) is { IsError: false } address ? address.Value : null;

    private async Task<DeviceReference?> GatewayOfAsync(DeviceProfileId id, CancellationToken cancellationToken)
        => (await profiles.GetAsync(id, cancellationToken))?.GatewayDeviceId;

    private async Task RefuseTakenAsync(
        string hex, ValidationContext<SetGatewayAddressCommand> context, CancellationToken cancellationToken)
    {
        SetGatewayAddressCommand command = context.InstanceToValidate;

        if (AddressOf(hex) is not { } address
            || await GatewayOfAsync(command.Id, cancellationToken) is not { } gateway
            || !await profiles.IsGatewayAddressTakenByOtherAsync(
                gateway, new GatewayNetworkId(command.NetworkId), address, command.Id, cancellationToken))
        {
            return;
        }

        context.MessageFormatter.AppendArgument("Address", address.ToString());
        context.MessageFormatter.AppendArgument("NetworkId", command.NetworkId);
        context.AddFailure(ValidationTexts.Template(DeviceProfileTexts.GatewayAddressTaken));
    }
}
