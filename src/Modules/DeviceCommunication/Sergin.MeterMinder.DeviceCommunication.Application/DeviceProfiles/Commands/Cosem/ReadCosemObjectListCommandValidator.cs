using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

// The shared COSEM rules (CosemRequestCheck) only: the target is fixed and needs no catalog, so any standard takes it.
internal sealed class ReadCosemObjectListCommandValidator : AbstractValidator<ReadCosemObjectListCommand>
{
    public ReadCosemObjectListCommandValidator(CosemRequestCheck check) => check.Apply(
        this,
        DeviceProfilePermissions.CosemRead,
        shape: () => { },
        catalog: () => { });
}
