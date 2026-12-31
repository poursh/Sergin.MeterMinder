using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.ConnectionProfiles.Commands.Create;

// A record created as the default raises ConnectionProfileMadeDefault; ClearPreviousDefaultHandler clears the old
// default in this same save.
internal sealed class CreateConnectionProfileCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IConnectionProfileRepository repository) : ICommandHandler<CreateConnectionProfileCommand, CreateConnectionProfileCommandResponse>
{
    public async Task<ErrorOr<CreateConnectionProfileCommandResponse>> Handle(
        CreateConnectionProfileCommand request, CancellationToken cancellationToken)
    {
        var settings = ConnectionProfile.Create(
            request.Name,
            request.ClientSap,
            request.ClientSystemTitle,
            request.SecurityPolicy,
            request.ResponseTimeout,
            request.MaxPduSize,
            request.IsDefault,
            new MaxParallelAssociations(request.MaxParallelAssociations),
            ClockTimeZone.From(request.ClockTimeZone));

        repository.Insert(settings);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new CreateConnectionProfileCommandResponse(settings.Id.Value);
    }
}
