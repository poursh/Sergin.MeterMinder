using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.Create;

// A record created as the default raises ConnectionSettingsMadeDefault; ClearPreviousDefaultHandler clears the old
// default in this same save.
internal sealed class CreateConnectionSettingsCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IConnectionSettingsRepository repository) : ICommandHandler<CreateConnectionSettingsCommand, CreateConnectionSettingsCommandResponse>
{
    public async Task<ErrorOr<CreateConnectionSettingsCommandResponse>> Handle(
        CreateConnectionSettingsCommand request, CancellationToken cancellationToken)
    {
        var settings = ConnectionSettings.Create(
            request.Name,
            request.ClientSap,
            request.ClientSystemTitle,
            request.SecurityPolicy,
            request.ResponseTimeout,
            request.MaxPduSize,
            request.IsDefault);

        repository.Insert(settings);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new CreateConnectionSettingsCommandResponse(settings.Id.Value);
    }
}
