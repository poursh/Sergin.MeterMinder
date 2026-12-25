using FluentValidation;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.ClearPassword;

// The profile's device is in the caller's reach and the caller holds the keys right on the current scope
// (DeviceProfileScopeCheck); a password not held is cleared to no effect.
internal sealed class ClearDevicePasswordCommandValidator : AbstractValidator<ClearDevicePasswordCommand>
{
    public ClearDevicePasswordCommandValidator(DeviceProfileScopeCheck scope)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ClearDevicePasswordCommand.Id));

        scope.Apply(this, DeviceProfilePermissions.Keys);
    }
}
