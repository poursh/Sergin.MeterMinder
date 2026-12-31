using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.ClearPassword;

// A password not held is cleared to no effect.
internal sealed class ClearDevicePasswordCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository repository) : ICommandHandler<ClearDevicePasswordCommand, ClearDevicePasswordCommandResponse>
{
    public async Task<ErrorOr<ClearDevicePasswordCommandResponse>> Handle(ClearDevicePasswordCommand request, CancellationToken cancellationToken)
    {
        DeviceProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.ClearPassword();

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ClearDevicePasswordCommandResponse(profile.Id.Value);
    }
}
