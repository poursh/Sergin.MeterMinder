using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Validations;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.Update;

// CreateDeviceCommandValidator's rules, with one difference: uniqueness excludes the device itself, so a save
// that keeps the device's own id passes. That is a local MustAsync over IsTakenByOtherAsync rather than
// MustBeUniqueIn, whose IsTakenAsync cannot tell "taken by me" from "taken by another"; the messages are
// MustBeUniqueIn's and MustExistIn's declared texts so the rules read alike.
// A new model may not change the device's kind while a link depends on it: a gateway keeps its kind while it has meters, a
// meter while it is under a gateway.
internal sealed class UpdateDeviceCommandValidator : AbstractValidator<UpdateDeviceCommand>
{
    public UpdateDeviceCommandValidator(IDeviceRepository devices, IManufacturerRepository manufacturers)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(UpdateDeviceCommand.Id));

        RuleFor(x => x.DeviceId.Value)
            .NotEmpty()
            .MaximumLength(DeviceId.MaxLength)
            .OverridePropertyName(nameof(UpdateDeviceCommand.DeviceId));

        RuleFor(x => x.DeviceModelId.Value)
            .NotEmpty()
            .OverridePropertyName(nameof(UpdateDeviceCommand.DeviceModelId));

        RuleFor(x => x.DeviceId)
            .MustAsync(async (command, deviceId, cancellationToken) =>
                !await devices.IsTakenByOtherAsync(deviceId, command.Id, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(CommonValidationTexts.MustBeUniqueIn))
            .When(x => !string.IsNullOrWhiteSpace(x.DeviceId.Value) && x.Id.Value != Guid.Empty);

        RuleFor(x => x.DeviceModelId)
            .MustExistIn(manufacturers.ModelExistsAsync, DeviceModelTexts.Singular)
            .When(x => x.DeviceModelId.Value != Guid.Empty);

        RuleFor(x => x.DeviceModelId)
            .CustomAsync(async (modelId, context, cancellationToken) =>
            {
                DeviceIntenralId id = context.InstanceToValidate.Id;
                DeviceKind? current = await devices.GetKindAsync(id, cancellationToken);
                DeviceKind? next = await manufacturers.GetModelKindAsync(modelId, cancellationToken);

                if (current is null || next is null || current == next)
                {
                    return;
                }

                if (current is DeviceKind.Gateway)
                {
                    await context.RefuseWhileItHasMetersAsync(devices, id, cancellationToken);
                }
                else if ((await devices.GetAsync(id, cancellationToken))?.GatewayId is { } gatewayId)
                {
                    await context.RefuseAlreadyUnderAsync(devices, gatewayId, cancellationToken);
                }
            })
            .When(x => x.DeviceModelId.Value != Guid.Empty && x.Id.Value != Guid.Empty);
    }
}
