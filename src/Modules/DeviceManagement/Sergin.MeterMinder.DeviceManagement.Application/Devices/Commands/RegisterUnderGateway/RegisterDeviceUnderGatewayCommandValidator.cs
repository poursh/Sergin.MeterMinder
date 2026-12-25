using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.RegisterUnderGateway;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices.Commands.RegisterUnderGateway;

// A device the caller cannot reach passes every rule here and is the handler's not-found. The rules stop at the first
// refusal: a gateway is told it cannot be registered, whatever the target is.
internal sealed class RegisterDeviceUnderGatewayCommandValidator : AbstractValidator<RegisterDeviceUnderGatewayCommand>
{
    public RegisterDeviceUnderGatewayCommandValidator(IDeviceRepository devices, ConcurrencyContext concurrency)
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        ClassLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(RegisterDeviceUnderGatewayCommand.Id));

        RuleFor(x => x.GatewayId.Value).NotEmpty().OverridePropertyName(nameof(RegisterDeviceUnderGatewayCommand.GatewayId));

        RuleFor(x => x.Id)
            .MustAsync(async (id, cancellationToken) =>
                await devices.GetKindAsync(id, cancellationToken) is not DeviceKind.Gateway)
            .WithMessage(_ => ValidationTexts.Template(DeviceTexts.GatewayUnderGateway));

        RuleFor(x => x.GatewayId)
            .MustAsync(async (gatewayId, cancellationToken) =>
                await devices.GetKindAsync(gatewayId, cancellationToken) is null or DeviceKind.Gateway)
            .WithMessage(_ => ValidationTexts.Template(DeviceTexts.NotGateway));

        RuleFor(x => x.Id).CustomAsync(async (id, context, cancellationToken) =>
        {
            Device? device = await devices.GetAsync(id, cancellationToken);

            if (device?.GatewayId is not { } current || current == context.InstanceToValidate.GatewayId)
            {
                return;
            }

            // Someone registered the meter after the caller read it: let the save answer the version conflict, so the
            // caller reloads instead of being told about a link they never saw. The save checks the same version, and a
            // version never comes back, so the link cannot be overwritten.
            if (concurrency.Expected is { } expected && !await devices.IsAtVersionAsync(id, expected, cancellationToken))
            {
                return;
            }

            await context.RefuseAlreadyUnderAsync(devices, current, cancellationToken);
        });
    }
}
