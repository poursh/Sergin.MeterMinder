using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetAudit;

// The audit of an unscoped profile is read through its device: out of reach reads as missing, and the read right must hold on the
// device's scope, not on any scope.
internal sealed class GetDeviceProfileAuditQueryCommandHandler(
    IGetDeviceProfileAuditQueryRepository repository, DeviceProfileScopeCheck scopeCheck)
    : IQueryHandler<GetDeviceProfileAuditQueryCommand, AuditInfo>
{
    public async Task<ErrorOr<AuditInfo>> Handle(GetDeviceProfileAuditQueryCommand request, CancellationToken cancellationToken)
    {
        if (!await scopeCheck.IsInReachAsync(request.Id, cancellationToken))
        {
            return Error.NotFound();
        }

        if (!await scopeCheck.HoldsOnCurrentScopeAsync(DeviceProfilePermissions.Read, cancellationToken))
        {
            return Error.Forbidden(
                DeviceProfileErrorCodes.NotPermittedOnScope, DeviceProfileTexts.ProfileNotPermittedOnScope.Detail.Default);
        }

        AuditInfo? audit = await repository.GetDeviceProfileAuditAsync(request.Id, cancellationToken);

        if (audit is null)
        {
            return Error.NotFound();
        }

        return audit;
    }
}
