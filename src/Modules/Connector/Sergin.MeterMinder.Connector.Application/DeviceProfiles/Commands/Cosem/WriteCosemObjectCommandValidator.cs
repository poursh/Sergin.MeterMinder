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

            RuleFor(x => x.Value).CustomAsync(async (value, context, cancellationToken) =>
            {
                CosemCatalogEntry? entry = await check.FindEntryAsync(context.InstanceToValidate.Id, context.InstanceToValidate.CatalogEntry, cancellationToken);
                if (entry is null)
                {
                    return; // the entry rules report it
                }

                if (entry.ValueKind != CosemValueKind.TypedValue)
                {
                    if (!string.IsNullOrEmpty(value))
                    {
                        context.AddFailure(ValidationTexts.Template(DeviceProfileTexts.CosemValueRefused));
                    }
                }
                else if (string.IsNullOrWhiteSpace(value))
                {
                    context.AddFailure(ValidationTexts.Template(DeviceProfileTexts.CosemValueRequired));
                }
                else
                {
                    string dataType = WriteCosemObjectCommandHandler.DataTypeOf(entry) ?? string.Empty;
                    if (CosemTypedValue.ToXml(dataType, value).IsError)
                    {
                        context.AddFailure(ValidationTexts.Template(DeviceProfileTexts.CosemValueFormat).Replace("{DataType}", dataType, StringComparison.Ordinal));
                    }
                }
            });
        });

    private static async Task<bool> TakesClockAsync(CosemRequestCheck check, WriteCosemObjectCommand command, CancellationToken cancellationToken)
        => (await check.FindEntryAsync(command.Id, command.CatalogEntry, cancellationToken))?.ValueKind == CosemValueKind.ClockValue;
}
