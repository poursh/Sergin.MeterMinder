using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.SetPassword;

// The validator has checked the password. It goes to the aggregate as a DevicePassword, which the EF converter protects on
// write: nothing here logs or returns it.
internal sealed class SetDevicePasswordCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository repository) : ICommandHandler<SetDevicePasswordCommand, SetDevicePasswordCommandResponse>
{
    public async Task<ErrorOr<SetDevicePasswordCommandResponse>> Handle(SetDevicePasswordCommand request, CancellationToken cancellationToken)
    {
        DeviceProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.SetPassword(new DevicePassword(request.Password));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SetDevicePasswordCommandResponse(profile.Id.Value);
    }
}
