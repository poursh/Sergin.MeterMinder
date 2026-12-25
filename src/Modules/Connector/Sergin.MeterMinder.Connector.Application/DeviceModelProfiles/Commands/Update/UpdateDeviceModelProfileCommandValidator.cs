using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.Update;

// A known standard, one for gateways only on a model the copy of DM's models knows as a gateway's (a model with no copy is
// refused, since nothing says what it is), and a connection profile chosen must exist (advisory: the foreign key is the
// guarantee). Not-found of the model profile is the handler's. Names already given to the model's devices are never judged here: a standard change keeps
// every name, and readiness says which ones the new standard does not accept.
internal sealed class UpdateDeviceModelProfileCommandValidator : AbstractValidator<UpdateDeviceModelProfileCommand>
{
    public UpdateDeviceModelProfileCommandValidator(
        IConnectionProfileRepository connectionProfiles, IDeviceModelProfileRepository modelProfiles, IDeviceRepository copy)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(UpdateDeviceModelProfileCommand.Id));

        RuleFor(x => x.Standard)
            .Cascade(CascadeMode.Stop)
            .IsInEnum()
            .MustAsync(async (command, standard, cancellationToken) =>
                !DeviceStandards.Get(standard).ForGatewaysOnly
                || await modelProfiles.GetAsync(command.Id, cancellationToken) is not { } profile
                || await copy.GetModelAsync(profile.DeviceModelId, cancellationToken) is { Kind: DeviceKind.Gateway })
            .WithMessage(_ => ValidationTexts.Template(DeviceModelProfileTexts.GoldcardForGatewaysOnly));

        RuleFor(x => x.ConnectionProfileId!)
            .MustExistIn(connectionProfiles, ConnectionProfileTexts.Singular)
            .When(x => x.ConnectionProfileId is not null);
    }
}
