using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

/// <summary>A named profile, a class and a well-formed OBIS code.</summary>
internal sealed class GetCosemObjectValuesQueryCommandValidator : AbstractValidator<GetCosemObjectValuesQueryCommand>
{
    public GetCosemObjectValuesQueryCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(GetCosemObjectValuesQueryCommand.Id));

        RuleFor(x => x.ClassId).GreaterThan((ushort)0);

        RuleFor(x => x.Obis)
            .Must(obis => !string.IsNullOrWhiteSpace(obis) && !Obis.Parse(obis).IsError)
            .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemObisFormat));
    }
}
