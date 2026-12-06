using FluentValidation;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.Delete;

internal sealed class DeleteConnectionSettingsCommandValidator : AbstractValidator<DeleteConnectionSettingsCommand>
{
    public DeleteConnectionSettingsCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(DeleteConnectionSettingsCommand.Id));
    }
}
