using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

// The shared COSEM rules (CosemRequestCheck), with an entry of the profile's catalog whose operation is Set or Action, and
// a value that fits the entry: a clock value (deviation -720..+840 or not specified) for an entered-clock entry, none for
// every other, a typed or shaped value for an entry of that kind, and the device's own name for a strong entry.
internal sealed class WriteCosemObjectCommandValidator : AbstractValidator<WriteCosemObjectCommand>
{
    private const short MinDeviation = -720;
    private const short MaxDeviation = 840;

    public WriteCosemObjectCommandValidator(CosemRequestCheck check, ICosemValueProtector protector) => check.Apply(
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

                if (entry is { ValueKind: CosemValueKind.Shaped, Shape: { } shape })
                {
                    CheckShaped(shape, value, protector, context);
                }
                else if (entry.ValueKind != CosemValueKind.TypedValue)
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

            RuleFor(x => x.ConfirmedName).CustomAsync(async (typed, context, cancellationToken) =>
            {
                WriteCosemObjectCommand command = context.InstanceToValidate;
                if ((await check.FindEntryAsync(command.Id, command.CatalogEntry, cancellationToken))?.Strong != true)
                {
                    return;
                }

                string? name = await check.NameOfAsync(command.Id, cancellationToken);
                if (name is null || !string.Equals(typed, name, StringComparison.Ordinal))
                {
                    context.AddFailure(ValidationTexts.Template(DeviceProfileTexts.CosemConfirmName).Replace("{Name}", name, StringComparison.Ordinal));
                }
            });
        });

    // Names the first wrong part alone: a list can have hundreds. The value is not in the message, since it may be a secret.
    private static void CheckShaped(CosemShape shape, string? value, ICosemValueProtector protector, ValidationContext<WriteCosemObjectCommand> context)
    {
        if (shape is not CosemNull && string.IsNullOrWhiteSpace(value))
        {
            context.AddFailure(ValidationTexts.Template(DeviceProfileTexts.CosemValueRequired));
            return;
        }

        bool isProtected = context.InstanceToValidate.ValueIsProtected;
        if (CosemShapeSecrets.Has(shape) && !isProtected)
        {
            context.AddFailure(ValidationTexts.Template(DeviceProfileTexts.CosemValueMustBeProtected));
            return;
        }

        string? entered = isProtected && value is not null ? protector.Unprotect(value) : value;
        if (isProtected && (entered is null || !CosemShapeSecrets.Has(shape)))
        {
            context.AddFailure(ValidationTexts.Template(DeviceProfileTexts.CosemValueShape));
            return;
        }

        ErrorOr<string> written = WriteCosemObjectCommandHandler.ShapedXml(shape, entered);
        if (!written.IsError)
        {
            return;
        }

        string path = written.FirstError.Code;
        context.AddFailure(path == CosemShapeWriter.RootPath
            ? ValidationTexts.Template(DeviceProfileTexts.CosemValueShape)
            : ValidationTexts.Template(DeviceProfileTexts.CosemValueShapeAt).Replace("{Path}", path, StringComparison.Ordinal));
    }

    private static async Task<bool> TakesClockAsync(CosemRequestCheck check, WriteCosemObjectCommand command, CancellationToken cancellationToken)
        => (await check.FindEntryAsync(command.Id, command.CatalogEntry, cancellationToken))?.ValueKind == CosemValueKind.ClockValue;
}
