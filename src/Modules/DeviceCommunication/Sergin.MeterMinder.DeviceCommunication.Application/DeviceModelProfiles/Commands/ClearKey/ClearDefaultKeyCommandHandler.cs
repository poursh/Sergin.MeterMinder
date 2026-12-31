using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.ClearKey;

// A key not held is cleared to no effect. A cleared default raises DeviceModelProfileChanged: the devices that inherited it
// forget their push counter and are judged again in this same save.
internal sealed class ClearDefaultKeyCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceModelProfileRepository repository) : ICommandHandler<ClearDefaultKeyCommand, ClearDefaultKeyCommandResponse>
{
    public async Task<ErrorOr<ClearDefaultKeyCommandResponse>> Handle(ClearDefaultKeyCommand request, CancellationToken cancellationToken)
    {
        DeviceModelProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.ClearDefaultKey(request.Key);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ClearDefaultKeyCommandResponse(profile.Id.Value);
    }
}
