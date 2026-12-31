using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

// The shared COSEM rules (CosemRequestCheck), with an entry of the profile's catalog whose operation is Get.
internal sealed class ReadCosemObjectCommandValidator : AbstractValidator<ReadCosemObjectCommand>
{
    public ReadCosemObjectCommandValidator(CosemRequestCheck check) => check.Apply(
        this,
        DeviceProfilePermissions.CosemRead,
        shape: () => RuleFor(x => x.CatalogEntry).NotEmpty(),
        catalog: () =>
        {
            RuleFor(x => x.CatalogEntry)
                .MustAsync(async (command, key, cancellationToken) => await check.FindEntryAsync(command.Id, key, cancellationToken) is not null)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.UnknownEntry.Detail))
                .OverridePropertyName(CosemErrorCodes.UnknownEntry);

            RuleFor(x => x.CatalogEntry)
                .MustAsync(async (command, key, cancellationToken) =>
                    (await check.FindEntryAsync(command.Id, key, cancellationToken))?.Operation == CosemOperation.Get)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.WrongOperation.Detail))
                .OverridePropertyName(CosemErrorCodes.WrongOperation);
        });
}
