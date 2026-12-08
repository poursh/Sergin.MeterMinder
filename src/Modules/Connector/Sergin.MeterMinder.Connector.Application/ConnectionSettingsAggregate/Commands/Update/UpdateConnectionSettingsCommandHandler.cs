using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.Update;

// A record made the default here raises ConnectionSettingsMadeDefault; ClearPreviousDefaultHandler clears the old default
// in this same save. That change is a domain-event handler's, so the expected version checks this record alone.
internal sealed class UpdateConnectionSettingsCommandHandler(
    IConnectorUnitOfWork unitOfWork,
    IConnectionSettingsRepository repository) : ICommandHandler<UpdateConnectionSettingsCommand, UpdateConnectionSettingsCommandResponse>
{
    public async Task<ErrorOr<UpdateConnectionSettingsCommandResponse>> Handle(
        UpdateConnectionSettingsCommand request, CancellationToken cancellationToken)
    {
        ConnectionSettings? settings = await repository.GetAsync(request.Id, cancellationToken);

        if (settings is null)
        {
            return Error.NotFound();
        }

        settings.Update(
            request.Name,
            request.ClientSap,
            request.ClientSystemTitle,
            request.SecurityPolicy,
            request.ResponseTimeout,
            request.MaxPduSize,
            request.IsDefault);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new UpdateConnectionSettingsCommandResponse(settings.Id.Value);
    }
}
