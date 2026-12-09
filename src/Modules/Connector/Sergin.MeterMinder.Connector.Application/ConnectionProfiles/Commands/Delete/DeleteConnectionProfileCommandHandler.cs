using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.Delete;

// Remove is a soft delete (SoftDeleteInterceptor). A record still used by a live device profile is refused by the validator.
// Its model defaults go first: a soft delete keeps owned rows, which would hold each model for a record no one sees.
internal sealed class DeleteConnectionProfileCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IConnectionProfileRepository repository) : ICommandHandler<DeleteConnectionProfileCommand, DeleteConnectionProfileCommandResponse>
{
    public async Task<ErrorOr<DeleteConnectionProfileCommandResponse>> Handle(
        DeleteConnectionProfileCommand request, CancellationToken cancellationToken)
    {
        ConnectionProfile? settings = await repository.GetAsync(request.Id, cancellationToken);

        if (settings is null)
        {
            return Error.NotFound();
        }

        settings.ClearModelDefaults();
        repository.Remove(settings);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new DeleteConnectionProfileCommandResponse(settings.Id.Value);
    }
}
