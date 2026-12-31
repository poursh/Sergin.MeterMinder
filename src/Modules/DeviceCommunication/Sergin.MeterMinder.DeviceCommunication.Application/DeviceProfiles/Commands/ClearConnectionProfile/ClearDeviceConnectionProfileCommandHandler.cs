using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.ClearConnectionProfile;

internal sealed class ClearDeviceConnectionProfileCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository repository) : ICommandHandler<ClearDeviceConnectionProfileCommand, ClearDeviceConnectionProfileCommandResponse>
{
    public async Task<ErrorOr<ClearDeviceConnectionProfileCommandResponse>> Handle(
        ClearDeviceConnectionProfileCommand request, CancellationToken cancellationToken)
    {
        DeviceProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        if (profile.ConnectionProfileId is not null)
        {
            profile.UseConnectionProfile(null);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ClearDeviceConnectionProfileCommandResponse(profile.Id.Value);
    }
}
