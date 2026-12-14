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
                .Must(x => x.Selection is not null || !CosemInterfaceClasses.NeedsSelectiveAccess(x.ClassId, x.Index))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.NeedsSelectiveAccess.Detail))
                .OverridePropertyName(CosemErrorCodes.NeedsSelectiveAccess);

            RuleFor(x => x)
                .Must(x => x.Selection is null || CosemInterfaceClasses.NeedsSelectiveAccess(x.ClassId, x.Index))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.SelectionNotAllowed.Detail))
                .OverridePropertyName(CosemErrorCodes.SelectionNotAllowed);

            // Only where a selection is allowed, so a wrong attribute reports one refusal, not two.
            RuleFor(x => x)
                .Must(x => IsValid(x.Selection!))
                .When(x => x.Selection is not null && CosemInterfaceClasses.NeedsSelectiveAccess(x.ClassId, x.Index))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.SelectionInvalid.Detail))
                .OverridePropertyName(CosemErrorCodes.SelectionInvalid);
        },
        catalog: () => { });

    // Exactly one pair: a range of two dates, first before last, at most MaxRangeDays; or entries from 1, first not after last,
    // at most MaxEntries.
    private static bool IsValid(CosemSelection selection)
    {
        bool anyRange = selection.FromUtc is not null || selection.ToUtc is not null;
        bool anyEntry = selection.FromEntry is not null || selection.ToEntry is not null;
        if (anyRange == anyEntry)
        {
            return false;
        }

        if (anyRange)
        {
            return selection is { FromUtc: { } from, ToUtc: { } to }
                && from < to
                && to - from <= TimeSpan.FromDays(CosemAccessSelection.MaxRangeDays);
        }

        return selection is { FromEntry: { } first, ToEntry: { } last }
            && first >= 1
            && first <= last
            && last - first + 1 <= CosemAccessSelection.MaxEntries;
    }
}
