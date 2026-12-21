using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Clear;
using Sergin.MeterMinder.Connector.Domain.Devices;

namespace Sergin.MeterMinder.Connector.Application.FirmwareObjectLists.Commands.Clear;

internal sealed class ClearFirmwareObjectListCommandValidator : AbstractValidator<ClearFirmwareObjectListCommand>
{
    public ClearFirmwareObjectListCommandValidator(IDeviceRepository copy)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ClearFirmwareObjectListCommand.Id));
        RuleFor(x => x.Id).MustBeLiveFirmware(copy).When(x => x.Id.Value != Guid.Empty);
    }
}
