using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.Update;

// A change raises DeviceModelProfileChanged, whose handler judges the model's devices again in this same save.
internal sealed class UpdateDeviceModelProfileCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceModelProfileRepository repository) : ICommandHandler<UpdateDeviceModelProfileCommand, UpdateDeviceModelProfileCommandResponse>
{
    public async Task<ErrorOr<UpdateDeviceModelProfileCommandResponse>> Handle(
        UpdateDeviceModelProfileCommand request, CancellationToken cancellationToken)
    {
        DeviceModelProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.Update(request.Standard, request.ConnectionProfileId);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new UpdateDeviceModelProfileCommandResponse(profile.Id.Value);
    }
}
