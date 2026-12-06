using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.AddModelDefault;

// A model is the default of one live record at most. Advisory: ix_connection_settings_model_device_model_id is the
// guarantee. The model's existence is DeviceManagement's: the Connector stores the id the picker offered.
internal sealed class AddModelDefaultCommandValidator : AbstractValidator<AddModelDefaultCommand>
{
    public AddModelDefaultCommandValidator(IConnectionSettingsRepository repository)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(AddModelDefaultCommand.Id));
        RuleFor(x => x.DeviceModelId.Value).NotEmpty().OverridePropertyName(nameof(AddModelDefaultCommand.DeviceModelId));

        RuleFor(x => x.DeviceModelId)
            .MustAsync(async (command, model, cancellationToken) =>
                await repository.GetForModelAsync(model.Value, cancellationToken) is not { } holder || holder.Id == command.Id)
            .WithMessage(_ => ValidationTexts.Template(ConnectionSettingsTexts.ModelMappedElsewhere))
            .When(x => x.DeviceModelId.Value != Guid.Empty);
    }
}
