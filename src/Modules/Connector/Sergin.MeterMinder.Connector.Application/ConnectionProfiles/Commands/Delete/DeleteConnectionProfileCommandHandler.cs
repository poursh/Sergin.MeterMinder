using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.Delete;

// Remove is a soft delete (SoftDeleteInterceptor). A record still used by a live device or model profile is refused by the validator.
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

        repository.Remove(settings);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new DeleteConnectionProfileCommandResponse(settings.Id.Value);
    }
}
