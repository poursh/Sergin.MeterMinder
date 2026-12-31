using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.SetPassword;

// The validator has checked the password. It goes to the aggregate as a DevicePassword, which the EF converter protects on
// write: nothing here logs or returns it. A changed default raises DeviceModelProfileChanged, whose handler judges the
// inheriting devices again in this same save.
internal sealed class SetDefaultPasswordCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceModelProfileRepository repository) : ICommandHandler<SetDefaultPasswordCommand, SetDefaultPasswordCommandResponse>
{
    public async Task<ErrorOr<SetDefaultPasswordCommandResponse>> Handle(SetDefaultPasswordCommand request, CancellationToken cancellationToken)
    {
        DeviceModelProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.SetDefaultPassword(new DevicePassword(request.Password));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SetDefaultPasswordCommandResponse(profile.Id.Value);
    }
}
