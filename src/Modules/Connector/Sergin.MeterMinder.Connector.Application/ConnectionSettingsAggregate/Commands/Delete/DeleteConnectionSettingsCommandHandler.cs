using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.Delete;

// Remove is a soft delete (SoftDeleteInterceptor). A record still used by a meter profile is refused by the validator
// once profiles exist.
internal sealed class DeleteConnectionSettingsCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IConnectionSettingsRepository repository) : ICommandHandler<DeleteConnectionSettingsCommand, DeleteConnectionSettingsCommandResponse>
{
    public async Task<ErrorOr<DeleteConnectionSettingsCommandResponse>> Handle(
        DeleteConnectionSettingsCommand request, CancellationToken cancellationToken)
    {
        ConnectionSettings? settings = await repository.GetAsync(request.Id, cancellationToken);

        if (settings is null)
        {
            return Error.NotFound();
        }

        repository.Remove(settings);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new DeleteConnectionSettingsCommandResponse(settings.Id.Value);
    }
}
