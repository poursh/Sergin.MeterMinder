using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetAudit;

internal sealed class GetConnectionSettingsAuditQueryCommandHandler(IGetConnectionSettingsAuditQueryRepository repository)
    : IQueryHandler<GetConnectionSettingsAuditQueryCommand, AuditInfo>
{
    public async Task<ErrorOr<AuditInfo>> Handle(GetConnectionSettingsAuditQueryCommand request, CancellationToken cancellationToken)
    {
        AuditInfo? audit = await repository.GetConnectionSettingsAuditAsync(request.Id, cancellationToken);

        if (audit is null)
        {
            return Error.NotFound();
        }

        return audit;
    }
}
