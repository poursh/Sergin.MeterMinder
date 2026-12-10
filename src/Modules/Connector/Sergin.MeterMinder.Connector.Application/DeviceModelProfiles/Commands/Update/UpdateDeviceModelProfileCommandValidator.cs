using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles;
using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.Update;

// A known standard, and a connection profile chosen must exist (advisory: the foreign key is the guarantee). Not-found of the
// model profile is the handler's. Names already given to the model's devices are never judged here: a standard change keeps
// every name, and readiness says which ones the new standard does not accept.
internal sealed class UpdateDeviceModelProfileCommandValidator : AbstractValidator<UpdateDeviceModelProfileCommand>
{
    public UpdateDeviceModelProfileCommandValidator(IConnectionProfileRepository connectionProfiles)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(UpdateDeviceModelProfileCommand.Id));

        RuleFor(x => x.Standard).IsInEnum();

        RuleFor(x => x.ConnectionProfileId!)
            .MustExistIn(connectionProfiles, ConnectionProfileTexts.Singular)
            .When(x => x.ConnectionProfileId is not null);
    }
}
