using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Update;

internal sealed class UpdateDeviceProfileCommandHandler(
    IConnectorUnitOfWork unitOfWork,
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

        profile.UseSettings(request.ConnectionProfileId);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new UpdateDeviceProfileCommandResponse(profile.Id.Value);
    }
}
