using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Promote;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.Promote;

// Advisory: the handler judges the device's list again, on the read it stores (PromoteCheck).
internal sealed class PromoteCosemObjectListCommandValidator : AbstractValidator<PromoteCosemObjectListCommand>
{
    public PromoteCosemObjectListCommandValidator(IDeviceRepository copy, PromoteCheck promote)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(PromoteCosemObjectListCommand.Id));
        RuleFor(x => x.DeviceProfileId.Value).NotEmpty().OverridePropertyName(nameof(PromoteCosemObjectListCommand.DeviceProfileId));
        RuleFor(x => x.Id).MustBeLiveFirmware(copy);

        promote.Apply(this, x => x.Id, x => x.DeviceProfileId);
    }
}
