using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetAudit;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists.Commands.GetAudit;

internal sealed class GetFirmwareObjectListAuditQueryCommandHandler(IFirmwareObjectListQueryRepository repository)
    : IQueryHandler<GetFirmwareObjectListAuditQueryCommand, AuditInfo>
{
    public async Task<ErrorOr<AuditInfo>> Handle(GetFirmwareObjectListAuditQueryCommand request, CancellationToken cancellationToken)
    {
        AuditInfo? audit = await repository.GetAuditAsync(request.Id, cancellationToken);

        if (audit is null)
        {
            return Error.NotFound();
        }

        return audit;
    }
}
