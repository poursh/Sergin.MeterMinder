using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.UnregisterFromGateway;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.UnregisterFromGateway;

internal sealed class UnregisterDeviceFromGatewayCommandValidator : AbstractValidator<UnregisterDeviceFromGatewayCommand>
{
    public UnregisterDeviceFromGatewayCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(UnregisterDeviceFromGatewayCommand.Id));
    }
}
