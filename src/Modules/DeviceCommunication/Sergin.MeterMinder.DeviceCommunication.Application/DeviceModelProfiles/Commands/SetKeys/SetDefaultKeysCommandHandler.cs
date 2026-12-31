using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.SetKeys;

// The validator has checked every key given; a blank one keeps the stored key. The keys go to the aggregate as DeviceKeys,
// which the EF converter protects on write: nothing here logs or returns them. A changed default raises
// DeviceModelProfileChanged, whose handler applies the counter rule to the inheriting devices in this same save.
internal sealed class SetDefaultKeysCommandHandler(
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceModelProfileRepository repository) : ICommandHandler<SetDefaultKeysCommand, SetDefaultKeysCommandResponse>
{
    public async Task<ErrorOr<SetDefaultKeysCommandResponse>> Handle(SetDefaultKeysCommand request, CancellationToken cancellationToken)
    {
        DeviceModelProfile? profile = await repository.GetAsync(request.Id, cancellationToken);

        if (profile is null)
        {
            return Error.NotFound();
        }

        profile.SetDefaultKeys(
            DeviceKeyHex.KeyOf(request.EncryptionKeyHex), DeviceKeyHex.KeyOf(request.AuthenticationKeyHex), DeviceKeyHex.KeyOf(request.MasterKeyHex));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SetDefaultKeysCommandResponse(profile.Id.Value);
    }
}
