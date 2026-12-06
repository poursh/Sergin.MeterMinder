using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.RemoveModelDefault;

internal sealed class RemoveModelDefaultCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IConnectionSettingsRepository repository) : ICommandHandler<RemoveModelDefaultCommand, RemoveModelDefaultCommandResponse>
{
    public async Task<ErrorOr<RemoveModelDefaultCommandResponse>> Handle(RemoveModelDefaultCommand request, CancellationToken cancellationToken)
    {
        ConnectionSettings? settings = await repository.GetAsync(request.Id, cancellationToken);

        if (settings is null)
        {
            return Error.NotFound();
        }

        settings.RemoveModelDefault(request.DeviceModelId);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new RemoveModelDefaultCommandResponse(settings.Id.Value);
    }
}
