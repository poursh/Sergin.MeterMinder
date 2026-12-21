using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Delete;
using Sergin.MeterMinder.Connector.Domain.Devices;

namespace Sergin.MeterMinder.Connector.Application.FirmwareObjectLists.Commands.Delete;

internal sealed class DeleteFirmwareObjectListCommandValidator : AbstractValidator<DeleteFirmwareObjectListCommand>
{
    public DeleteFirmwareObjectListCommandValidator(IDeviceRepository copy)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(DeleteFirmwareObjectListCommand.Id));
        RuleFor(x => x.Id).MustBeLiveFirmware(copy).When(x => x.Id.Value != Guid.Empty);
    }
}
