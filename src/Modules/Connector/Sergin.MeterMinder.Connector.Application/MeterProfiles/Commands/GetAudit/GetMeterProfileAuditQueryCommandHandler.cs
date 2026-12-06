using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetAudit;

internal sealed class GetMeterProfileAuditQueryCommandHandler(IGetMeterProfileAuditQueryRepository repository)
    : IQueryHandler<GetMeterProfileAuditQueryCommand, AuditInfo>
{
    public async Task<ErrorOr<AuditInfo>> Handle(GetMeterProfileAuditQueryCommand request, CancellationToken cancellationToken)
    {
        AuditInfo? audit = await repository.GetMeterProfileAuditAsync(request.Id, cancellationToken);

        if (audit is null)
        {
            return Error.NotFound();
        }

        return audit;
    }
}
