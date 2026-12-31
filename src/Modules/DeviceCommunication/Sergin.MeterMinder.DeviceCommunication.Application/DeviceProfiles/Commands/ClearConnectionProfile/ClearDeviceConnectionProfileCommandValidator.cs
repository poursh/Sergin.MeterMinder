using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.ClearConnectionProfile;

// The profile's device is in the caller's reach and the caller holds the update right on the current scope
// (DeviceProfileScopeCheck).
internal sealed class ClearDeviceConnectionProfileCommandValidator : AbstractValidator<ClearDeviceConnectionProfileCommand>
{
    public ClearDeviceConnectionProfileCommandValidator(DeviceProfileScopeCheck scope)
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(ClearDeviceConnectionProfileCommand.Id));

        scope.Apply(this, DeviceProfilePermissions.Update);
    }
}
