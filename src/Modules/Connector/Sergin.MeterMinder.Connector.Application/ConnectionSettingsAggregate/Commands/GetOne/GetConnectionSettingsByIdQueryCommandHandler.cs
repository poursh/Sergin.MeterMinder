using Sergin.SharedKernel.Application.Concurrency;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetOne;

// The version goes out beside the response, through the scope's ConcurrencyContext, never on the record.
internal sealed class GetConnectionSettingsByIdQueryCommandHandler(IGetConnectionSettingsQueryRepository repository, ConcurrencyContext concurrency)
    : VersionedQueryHandler<GetConnectionSettingsByIdQueryCommand, ConnectionSettingsQueryResponse>(concurrency)
{
    public override async Task<ErrorOr<Versioned<ConnectionSettingsQueryResponse>>> HandleVersioned(
        GetConnectionSettingsByIdQueryCommand request, CancellationToken cancellationToken)
    {
        Versioned<ConnectionSettingsQueryResponse>? res = await repository.GetConnectionSettingsById(request.Id, cancellationToken);

        if (res is null)
        {
            return Error.NotFound();
        }

        return res;
    }
}
