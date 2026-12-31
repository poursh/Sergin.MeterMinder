using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Delete;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.Delete;

internal sealed class DeleteFirmwareObjectListCommandValidator : AbstractValidator<DeleteFirmwareObjectListCommand>
{
    public DeleteFirmwareObjectListCommandValidator(IDeviceRepository copy)
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(DeleteFirmwareObjectListCommand.Id));
        RuleFor(x => x.Id).MustBeLiveFirmware(copy).When(x => x.Id.Value != Guid.Empty);
    }
}
