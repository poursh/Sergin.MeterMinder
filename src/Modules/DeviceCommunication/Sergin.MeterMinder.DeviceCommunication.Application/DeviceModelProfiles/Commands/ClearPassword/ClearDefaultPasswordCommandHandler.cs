using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.ClearPassword;

// A password not held is cleared to no effect. A cleared default raises DeviceModelProfileChanged: the devices that inherited
// it are judged again in this same save.
internal sealed class ClearDefaultPasswordCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceModelProfileRepository repository) : ICommandHandler<ClearDefaultPasswordCommand, ClearDefaultPasswordCommandResponse>
{
    public async Task<ErrorOr<ClearDefaultPasswordCommandResponse>> Handle(ClearDefaultPasswordCommand request, CancellationToken cancellationToken)
    {
        DeviceModelProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.ClearDefaultPassword();

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ClearDefaultPasswordCommandResponse(profile.Id.Value);
    }
}
