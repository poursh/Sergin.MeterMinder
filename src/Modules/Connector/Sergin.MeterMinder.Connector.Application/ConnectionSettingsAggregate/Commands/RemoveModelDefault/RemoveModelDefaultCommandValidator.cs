using FluentValidation;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.RemoveModelDefault;

internal sealed class RemoveModelDefaultCommandValidator : AbstractValidator<RemoveModelDefaultCommand>
{
    public RemoveModelDefaultCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(RemoveModelDefaultCommand.Id));
        RuleFor(x => x.DeviceModelId.Value).NotEmpty().OverridePropertyName(nameof(RemoveModelDefaultCommand.DeviceModelId));
    }
}
