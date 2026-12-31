using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>A named profile.</summary>
internal sealed class GetCosemObjectListQueryCommandValidator : AbstractValidator<GetCosemObjectListQueryCommand>
{
    public GetCosemObjectListQueryCommandValidator() =>
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(GetCosemObjectListQueryCommand.Id));
}
