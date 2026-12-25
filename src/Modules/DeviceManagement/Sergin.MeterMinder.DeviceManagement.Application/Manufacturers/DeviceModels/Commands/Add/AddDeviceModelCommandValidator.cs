using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Commands.Add;

// Shape only. Two rules are deliberately absent: manufacturer existence (the handler loads the aggregate and
// answers NotFound — a MustExistIn here would query for an answer the handler is about to get anyway) and name
// uniqueness (Manufacturer.AddModel holds that invariant; the composite unique index is the guarantee).
internal sealed class AddDeviceModelCommandValidator : AbstractValidator<AddDeviceModelCommand>
{
    public AddDeviceModelCommandValidator()
    {
        RuleFor(x => x.RootId.Value)
            .NotEmpty()
            .OverridePropertyName(nameof(AddDeviceModelCommand.RootId));

        RuleFor(x => x.Name.Value)
            .NotEmpty()
            .MaximumLength(DeviceModelName.MaxLength)
            .OverridePropertyName(nameof(AddDeviceModelCommand.Name));

        RuleFor(x => x.Kind)
            .IsInEnum();
    }
}
