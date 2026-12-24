using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.Delete;

// A soft delete fires no foreign key, so dm.device.gateway_id's RESTRICT does not stop a gateway with meters from going:
// this rule does. The meters count in every scope and whatever kind the device is now, since its model may have changed in a
// race, but only for a device the caller can reach; any other is the handler's not-found, with no count given away.
internal sealed class DeleteDeviceCommandValidator : AbstractValidator<DeleteDeviceCommand>
{
    public DeleteDeviceCommandValidator(IDeviceRepository devices)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(DeleteDeviceCommand.Id));

        RuleFor(x => x.Id)
            .CustomAsync(async (id, context, cancellationToken) =>
            {
                if (await devices.GetKindAsync(id, cancellationToken) is not null)
                {
                    await context.RefuseWhileItHasMetersAsync(devices, id, cancellationToken);
                }
            })
            .When(x => x.Id.Value != Guid.Empty);
    }
}
