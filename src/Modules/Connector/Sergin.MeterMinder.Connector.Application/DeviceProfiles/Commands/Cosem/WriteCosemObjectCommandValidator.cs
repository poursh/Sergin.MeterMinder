using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

// The shared COSEM rules (CosemRequestCheck), with an entry of the profile's catalog whose operation is Set or Action, and
// a value that fits the entry: a clock value (deviation -720..+840 or not specified) for an entered-clock entry, none for
// every other.
internal sealed class WriteCosemObjectCommandValidator : AbstractValidator<WriteCosemObjectCommand>
{
    private const short MinDeviation = -720;
    private const short MaxDeviation = 840;

    public WriteCosemObjectCommandValidator(CosemRequestCheck check) => check.Apply(
        this,
        DeviceProfilePermissions.CosemWrite,
        shape: () =>
        {
            RuleFor(x => x.CatalogEntry).NotEmpty();

            RuleFor(x => x.Clock!.DeviationMinutes)
                .InclusiveBetween(MinDeviation, MaxDeviation)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemDeviationRange))
                .OverridePropertyName(nameof(WriteCosemObjectCommand.Clock))
                .When(x => x.Clock?.DeviationMinutes is not null);
        },
        catalog: () =>
        {
            RuleFor(x => x.CatalogEntry)
                .MustAsync(async (command, key, cancellationToken) => await check.FindEntryAsync(command.Id, key, cancellationToken) is not null)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.UnknownEntry.Detail))
                .OverridePropertyName(CosemErrorCodes.UnknownEntry);

            RuleFor(x => x.CatalogEntry)
                .MustAsync(async (command, key, cancellationToken) =>
                    (await check.FindEntryAsync(command.Id, key, cancellationToken))?.Operation is CosemOperation.Set or CosemOperation.Action)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.WrongOperation.Detail))
                .OverridePropertyName(CosemErrorCodes.WrongOperation);

            RuleFor(x => x.Clock)
                .MustAsync(async (command, clock, cancellationToken) =>
                    clock is not null || !await TakesClockAsync(check, command, cancellationToken))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemClockRequired));

            RuleFor(x => x.Clock)
                .MustAsync(async (command, clock, cancellationToken) =>
                    clock is null || await TakesClockAsync(check, command, cancellationToken))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemValueNotExpected));

            RuleFor(x => x.Value)
                .MustAsync(async (command, value, cancellationToken) =>
                    !string.IsNullOrWhiteSpace(value) || !await TakesValueAsync(check, command, cancellationToken))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemValueRequired));

            RuleFor(x => x.Value)
                .MustAsync(async (command, value, cancellationToken) =>
                    string.IsNullOrEmpty(value) || await TakesValueAsync(check, command, cancellationToken))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemValueRefused));

            RuleFor(x => x.Value)
                .MustAsync(async (command, value, cancellationToken) =>
                    await FitsAsync(check, command, value, cancellationToken))
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemValueFormat));
        });

    private static async Task<bool> TakesValueAsync(CosemRequestCheck check, WriteCosemObjectCommand command, CancellationToken cancellationToken)
        => (await check.FindEntryAsync(command.Id, command.CatalogEntry, cancellationToken))?.ValueKind == CosemValueKind.TypedValue;

    // A typed entry whose text is present must convert to its attribute's data type (an absent text is the required rule's).
    private static async Task<bool> FitsAsync(CosemRequestCheck check, WriteCosemObjectCommand command, string? value, CancellationToken cancellationToken)
    {
        CosemCatalogEntry? entry = await check.FindEntryAsync(command.Id, command.CatalogEntry, cancellationToken);
        if (entry?.ValueKind != CosemValueKind.TypedValue || string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        string? dataType = WriteCosemObjectCommandHandler.DataTypeOf(entry);
        return dataType is not null && !CosemTypedValue.ToXml(dataType, value).IsError;
    }

    private static async Task<bool> TakesClockAsync(CosemRequestCheck check, WriteCosemObjectCommand command, CancellationToken cancellationToken)
        => (await check.FindEntryAsync(command.Id, command.CatalogEntry, cancellationToken))?.ValueKind == CosemValueKind.ClockValue;
}
