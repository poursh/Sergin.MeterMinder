using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Clear;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.Clear;

internal sealed class ClearFirmwareObjectListCommandValidator : AbstractValidator<ClearFirmwareObjectListCommand>
{
    public ClearFirmwareObjectListCommandValidator(IDeviceRepository copy)
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ClearFirmwareObjectListCommand.Id));
        RuleFor(x => x.Id).MustBeLiveFirmware(copy).When(x => x.Id.Value != Guid.Empty);
    }
}
