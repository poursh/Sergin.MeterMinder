using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.ClearFirmwareConnection;

// A version with no connection profile of its own is cleared to no effect.
internal sealed class ClearFirmwareConnectionCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceModelProfileRepository repository) : ICommandHandler<ClearFirmwareConnectionCommand, ClearFirmwareConnectionCommandResponse>
{
    public async Task<ErrorOr<ClearFirmwareConnectionCommandResponse>> Handle(
        ClearFirmwareConnectionCommand request, CancellationToken cancellationToken)
    {
        DeviceModelProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.ClearFirmwareConnection(request.FirmwareVersionId);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ClearFirmwareConnectionCommandResponse(profile.Id.Value);
    }
}
