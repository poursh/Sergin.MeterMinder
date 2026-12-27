using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

// The shared COSEM rules (CosemRequestCheck), with a well-formed attribute address (the free-form shape of a Get) and the selection
// that attribute needs, if any. No catalog entry: any attribute of any object, so any standard takes it.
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
                .Must(x => x.Selection is null || CosemInterfaceClasses.NeedsSelectiveAccess(x.ClassId, x.Index))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.SelectionNotAllowed.Detail))
                .OverridePropertyName(CosemErrorCodes.SelectionNotAllowed);

            // Only where a selection is allowed, so a wrong attribute reports one refusal, not two.
            RuleFor(x => x)
                .Must(x => IsValid(x.Selection!))
                .When(x => x.Selection is not null && CosemInterfaceClasses.NeedsSelectiveAccess(x.ClassId, x.Index))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.SelectionInvalid.Detail))
                .OverridePropertyName(CosemErrorCodes.SelectionInvalid);

            RuleFor(x => x)
                .Must(x => x.Selection is null && IsValid(x.MeterSelection!))
                .When(x => x.MeterSelection is not null)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemMeterSelectionInvalid))
                .OverridePropertyName(CosemErrorCodes.SelectionInvalid);
        },
        catalog: () =>
        {
            RuleFor(x => x)
                .MustAsync(async (x, cancellationToken) => !await check.IsReadByMeterAsync(x.Id, x.ClassId, x.Obis, x.Index, cancellationToken))
                .When(x => x.MeterSelection is null)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.NeedsMeterSelection.Detail))
                .OverridePropertyName(CosemErrorCodes.NeedsMeterSelection);

            RuleFor(x => x)
                .MustAsync(async (x, cancellationToken) => await check.IsReadByMeterAsync(x.Id, x.ClassId, x.Obis, x.Index, cancellationToken))
                .When(x => x.MeterSelection is not null)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemMeterSelectionNotAllowed))
                .OverridePropertyName(CosemErrorCodes.SelectionNotAllowed);

            // After the two above, so a buffer that is read by meter is not said to be read by date or by rows.
            RuleFor(x => x)
                .Must(x => x.Selection is not null || x.MeterSelection is not null || !CosemInterfaceClasses.NeedsSelectiveAccess(x.ClassId, x.Index))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.NeedsSelectiveAccess.Detail))
                .OverridePropertyName(CosemErrorCodes.NeedsSelectiveAccess);
        });

    private static bool IsValid(CosemMeterSelection selection) =>
        !string.IsNullOrWhiteSpace(selection.MeterNumber)
        && selection.MeterNumber.Length <= CosemAccessSelection.MaxMeterNumberLength
        && selection.MeterNumber.All(character => character is >= ' ' and <= '~')
        && selection.From < selection.To
        && selection.To - selection.From <= TimeSpan.FromDays(CosemAccessSelection.MaxRangeDays);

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
