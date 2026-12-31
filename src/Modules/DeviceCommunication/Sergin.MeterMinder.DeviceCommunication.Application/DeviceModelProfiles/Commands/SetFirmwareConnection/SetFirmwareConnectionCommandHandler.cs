using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.SetFirmwareConnection;

// Raises DeviceModelProfileChanged only when the connection profile differs, so the devices expecting the version are
// reconsidered in this same save.
internal sealed class SetFirmwareConnectionCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceModelProfileRepository repository) : ICommandHandler<SetFirmwareConnectionCommand, SetFirmwareConnectionCommandResponse>
{
    public async Task<ErrorOr<SetFirmwareConnectionCommandResponse>> Handle(
        SetFirmwareConnectionCommand request, CancellationToken cancellationToken)
    {
        DeviceModelProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.SetFirmwareConnection(request.FirmwareVersionId, request.ConnectionProfileId);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SetFirmwareConnectionCommandResponse(profile.Id.Value);
    }
}
