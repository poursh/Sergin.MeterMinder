using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.Delete;

// A soft delete fires no foreign key, so dm.device.gateway_id's RESTRICT does not stop a gateway with meters from going:
// this rule does. The meters count in every scope, but only for a gateway the caller can reach; any other device is the
// handler's not-found, with no count given away.
internal sealed class DeleteDeviceCommandValidator : AbstractValidator<DeleteDeviceCommand>
{
    public DeleteDeviceCommandValidator(IDeviceRepository devices)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(DeleteDeviceCommand.Id));

        RuleFor(x => x.Id)
            .CustomAsync(async (id, context, cancellationToken) =>
            {
                if (await devices.GetKindAsync(id, cancellationToken) is DeviceKind.Gateway)
                {
                    await context.RefuseWhileItHasMetersAsync(devices, id, cancellationToken);
                }
            })
            .When(x => x.Id.Value != Guid.Empty);
    }
}
