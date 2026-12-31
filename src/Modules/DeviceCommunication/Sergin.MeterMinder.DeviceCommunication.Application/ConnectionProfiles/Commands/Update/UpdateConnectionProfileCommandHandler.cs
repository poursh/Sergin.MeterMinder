using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.Update;

// A record made the default here raises ConnectionProfileMadeDefault; ClearPreviousDefaultHandler clears the old default
// in this same save. That change is a domain-event handler's, so the expected version checks this record alone.
internal sealed class UpdateConnectionProfileCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IConnectionProfileRepository repository) : ICommandHandler<UpdateConnectionProfileCommand, UpdateConnectionProfileCommandResponse>
{
    public async Task<ErrorOr<UpdateConnectionProfileCommandResponse>> Handle(
        UpdateConnectionProfileCommand request, CancellationToken cancellationToken)
    {
        ConnectionProfile? settings = await repository.GetAsync(request.Id, cancellationToken);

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
            request.IsDefault,
            request.MaxParallelAssociations is { } limit ? new MaxParallelAssociations(limit) : settings.MaxParallelAssociations,
            ClockTimeZone.From(request.ClockTimeZone));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new UpdateConnectionProfileCommandResponse(settings.Id.Value);
    }
}
