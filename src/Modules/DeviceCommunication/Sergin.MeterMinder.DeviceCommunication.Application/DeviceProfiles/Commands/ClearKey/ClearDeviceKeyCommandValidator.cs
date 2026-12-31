using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.ClearKey;

// The profile's device is in the caller's reach and the caller holds the keys right on the current scope
// (DeviceProfileScopeCheck); a key not held is cleared to no effect.
internal sealed class ClearDeviceKeyCommandValidator : AbstractValidator<ClearDeviceKeyCommand>
{
    public ClearDeviceKeyCommandValidator(DeviceProfileScopeCheck scope)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ClearDeviceKeyCommand.Id));

        scope.Apply(this, DeviceProfilePermissions.Keys);

        scope.WhenCleared(this, () => RuleFor(x => x.Key).IsInEnum());
    }
}
