using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>The history's paging: a 1-based page of 1 to 50 requests, on a named profile.</summary>
internal sealed class GetCosemRequestsQueryCommandValidator : AbstractValidator<GetCosemRequestsQueryCommand>
{
    public const int MaxPageSize = 50;

    public GetCosemRequestsQueryCommandValidator()
    {
        RuleFor(x => x.Id.Value).NotEmpty().OverridePropertyName(nameof(GetCosemRequestsQueryCommand.Id));
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, MaxPageSize);
    }
}
