using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Update;

// The validator has judged the name and the title against the device's standard; readiness, re-run in the save, settles the
// status and, under a deriving standard, the title.
internal sealed class UpdateDeviceProfileCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository repository) : ICommandHandler<UpdateDeviceProfileCommand, UpdateDeviceProfileCommandResponse>
{
    public async Task<ErrorOr<UpdateDeviceProfileCommandResponse>> Handle(UpdateDeviceProfileCommand request, CancellationToken cancellationToken)
    {
        DeviceProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        if (request.LogicalDeviceName is { } name && name != profile.LogicalDeviceName)
        {
            profile.Rename(name);
        }

        if (!string.IsNullOrWhiteSpace(request.SystemTitleHex))
        {
            var title = new SystemTitle(Convert.FromHexString(request.SystemTitleHex.Trim()));

            if (title != profile.SystemTitle)
            {
                profile.EnterSystemTitle(title);
            }
        }

        if (request.ConnectionProfileId != profile.ConnectionProfileId)
        {
            profile.UseConnectionProfile(request.ConnectionProfileId);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new UpdateDeviceProfileCommandResponse(profile.Id.Value);
    }
}
