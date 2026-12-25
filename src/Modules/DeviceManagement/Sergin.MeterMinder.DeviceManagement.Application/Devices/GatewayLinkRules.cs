using FluentValidation;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceManagement.Application.Devices;

/// <summary>
/// The refusals about the link between a meter and its gateway that more than one device command makes. Advisory, like every
/// repository rule: a change to another device between the check and the save is not seen.
/// </summary>
internal static class GatewayLinkRules
{
    /// <summary>Refuses when live meters, in any scope, are registered under the gateway, and says how many.</summary>
    public static async Task RefuseWhileItHasMetersAsync<T>(
        this ValidationContext<T> context, IDeviceRepository devices, DeviceIntenralId gatewayId, CancellationToken cancellationToken)
    {
        int count = await devices.CountMetersOfGatewayAsync(gatewayId, cancellationToken);

        if (count > 0)
        {
            context.MessageFormatter.AppendArgument("count", count);
            context.AddFailure(ValidationTexts.Template(DeviceTexts.GatewayHasMeters));
        }
    }

    /// <summary>Refuses because the meter is under <paramref name="gatewayId"/>, naming it only to a caller who can reach it.</summary>
    public static async Task RefuseAlreadyUnderAsync<T>(
        this ValidationContext<T> context, IDeviceRepository devices, DeviceIntenralId gatewayId, CancellationToken cancellationToken)
    {
        Device? gateway = await devices.GetAsync(gatewayId, cancellationToken);

        if (gateway is null)
        {
            context.AddFailure(ValidationTexts.Template(DeviceTexts.AlreadyUnderHiddenGateway));
            return;
        }

        context.MessageFormatter.AppendArgument("gateway", gateway.DeviceId.Value);
        context.AddFailure(ValidationTexts.Template(DeviceTexts.AlreadyUnderGateway));
    }
}
