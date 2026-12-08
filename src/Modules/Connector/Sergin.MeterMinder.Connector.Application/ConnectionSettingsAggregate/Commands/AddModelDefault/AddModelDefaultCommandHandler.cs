using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.AddModelDefault;

internal sealed class AddModelDefaultCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IConnectionSettingsRepository repository) : ICommandHandler<AddModelDefaultCommand, AddModelDefaultCommandResponse>
{
    public async Task<ErrorOr<AddModelDefaultCommandResponse>> Handle(AddModelDefaultCommand request, CancellationToken cancellationToken)
    {
        ConnectionSettings? settings = await repository.GetAsync(request.Id, cancellationToken);

        if (settings is null)
        {
            return Error.NotFound();
        }

        settings.AddModelDefault(request.DeviceModelId);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AddModelDefaultCommandResponse(settings.Id.Value);
    }
}
