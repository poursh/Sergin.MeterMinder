using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

// The shared COSEM rules (CosemRequestCheck), with a well-formed attribute address (the free-form shape of a Get) that does not
// need selective access. No catalog: any attribute of any object, so any standard takes it.
internal sealed class ReadCosemAttributeCommandValidator : AbstractValidator<ReadCosemAttributeCommand>
{
    public ReadCosemAttributeCommandValidator(CosemRequestCheck check) => check.Apply(
        this,
        DeviceProfilePermissions.CosemRead,
        shape: () =>
        {
            RuleFor(x => x.ClassId).GreaterThan((ushort)0);

            RuleFor(x => x.Obis)
                .Must(obis => !string.IsNullOrWhiteSpace(obis) && !Obis.Parse(obis).IsError)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemObisFormat));

            RuleFor(x => x.Index).GreaterThan((byte)0);

            RuleFor(x => x)
                .Must(x => !CosemInterfaceClasses.NeedsSelectiveAccess(x.ClassId, x.Index))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.NeedsSelectiveAccess.Detail))
                .OverridePropertyName(CosemErrorCodes.NeedsSelectiveAccess);
        },
        catalog: () => { });
}
