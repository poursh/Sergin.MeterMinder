using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.Create;

// Advisory: the handler judges a given device's list again, on the read it stores (PromoteCheck).
internal sealed class CreateFirmwareObjectListCommandValidator : AbstractValidator<CreateFirmwareObjectListCommand>
{
    public CreateFirmwareObjectListCommandValidator(IDeviceRepository copy, PromoteCheck promote, StandardObjects standard)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.FirmwareVersionId.Value).NotEmpty().OverridePropertyName(nameof(CreateFirmwareObjectListCommand.FirmwareVersionId));
        RuleFor(x => x.FirmwareVersionId).MustBeLiveFirmware(copy);

        When(x => x.FromStandard, () =>
        {
            RuleFor(x => x.DeviceProfileId).Null().WithMessage(_ => ValidationTexts.Template(FirmwareObjectListTexts.OneSourceOnly));
            RuleFor(x => x.FirmwareVersionId)
                .MustAsync(async (id, cancellationToken) => (await standard.OfAsync(id, cancellationToken)).Count > 0)
                .WithMessage(_ => ValidationTexts.Template(FirmwareObjectListTexts.StandardListsNothing));
        });

        When(x => x.DeviceProfileId is not null, () =>
        {
            RuleFor(x => x.DeviceProfileId!.Value).NotEmpty().OverridePropertyName(nameof(CreateFirmwareObjectListCommand.DeviceProfileId));

            promote.Apply(this, x => x.FirmwareVersionId, x => x.DeviceProfileId!);
        });
    }
}
