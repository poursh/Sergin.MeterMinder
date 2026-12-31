using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ReadFirmware;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.ReadFirmware;

// The shared COSEM rules (CosemRequestCheck): the device in the caller's reach, the right on the current scope, a Ready profile,
// no unfinished request. The target is fixed, so there is no shape and no catalog.
internal sealed class ReadDeviceFirmwareCommandValidator : AbstractValidator<ReadDeviceFirmwareCommand>
{
    public ReadDeviceFirmwareCommandValidator(CosemRequestCheck check) => check.Apply(
        this,
        DeviceProfilePermissions.CosemRead,
        shape: () => { },
        catalog: () => { });
}
